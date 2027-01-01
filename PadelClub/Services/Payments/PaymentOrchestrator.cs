using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Services;

// ثبت تاریخچه تراکنش/تلاش و تأیید idempotent درگاه‌ها
public class PaymentOrchestrator
{
    private readonly AppDbContext _db;
    private readonly PaymentGatewayFactory _factory;
    private readonly ILogger<PaymentOrchestrator> _log;

    public PaymentOrchestrator(AppDbContext db, PaymentGatewayFactory factory, ILogger<PaymentOrchestrator> log)
    {
        _db = db;
        _factory = factory;
        _log = log;
    }

    public IPaymentGateway Resolve(string? gatewayKey, bool isProduction) => _factory.Resolve(gatewayKey, isProduction);

    public async Task<PaymentTransaction> CreateTransactionAsync(
        PaymentTransactionKind kind, int referenceId, string gateway, decimal amount, CancellationToken ct = default)
    {
        var tx = new PaymentTransaction
        {
            Kind = kind,
            ReferenceId = referenceId,
            Gateway = gateway,
            Amount = amount,
            Status = PaymentTransactionStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };
        _db.PaymentTransactions.Add(tx);
        await _db.SaveChangesAsync(ct);
        return tx;
    }

    public async Task AddAttemptAsync(PaymentTransaction tx, PaymentAttemptStatus status, string? detail, CancellationToken ct = default)
    {
        var lastNo = await _db.PaymentAttempts
            .Where(a => a.PaymentTransactionId == tx.Id)
            .OrderByDescending(a => a.AttemptNo)
            .Select(a => (int?)a.AttemptNo)
            .FirstOrDefaultAsync(ct) ?? 0;
        _db.PaymentAttempts.Add(new PaymentAttempt
        {
            PaymentTransactionId = tx.Id,
            AttemptNo = lastNo + 1,
            Status = status,
            Detail = detail is null ? null : detail[..Math.Min(detail.Length, 500)],
            RequestedAt = DateTime.UtcNow,
            VerifiedAt = status == PaymentAttemptStatus.Pending ? null : DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }

    // تأیید idempotent: اگر تراکنش قبلاً موفق شده دوباره درگاه صدا زده نمی‌شود
    public async Task<GatewayVerifyResult> VerifyIdempotentAsync(
        PaymentTransaction tx, string gatewayKey, string authority, bool isProduction, CancellationToken ct = default)
    {
        if (tx.Status == PaymentTransactionStatus.Success)
            return new GatewayVerifyResult(true, tx.TrackingCode, null);

        var gateway = _factory.Resolve(gatewayKey, isProduction);
        var result = await gateway.VerifyAsync(authority, tx.Amount, ct);

        if (result.Success)
        {
            tx.Status = PaymentTransactionStatus.Success;
            tx.TrackingCode = result.RefId ?? PaymentService.NewTrackingCode();
            tx.VerifiedAt = DateTime.UtcNow;
        }
        else if (result.Error == "NETWORK")
        {
            await AddAttemptAsync(tx, PaymentAttemptStatus.NetworkError, result.Error, ct);
            return result; // Pending می‌ماند تا Reconciliation
        }
        else
        {
            tx.Status = PaymentTransactionStatus.Failed;
            tx.Error = result.Error;
        }
        await AddAttemptAsync(tx,
            result.Success ? PaymentAttemptStatus.Success : PaymentAttemptStatus.Failed,
            result.Error, ct);
        await _db.SaveChangesAsync(ct);
        return result;
    }
}
