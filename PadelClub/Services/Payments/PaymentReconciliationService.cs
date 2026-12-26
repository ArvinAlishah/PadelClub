using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PadelClub.Data;

namespace PadelClub.Services;

// reconcile پرداخت‌های Pending که کاربر هرگز از درگاه برنگشته است
public class PaymentReconciliationService
{
    public const int StaleMinutes = 2;
    // تا این مدت «تأیید نشده» یعنی شاید کاربر هنوز در صفحه درگاه است؛ پرداخت Pending می‌ماند
    public const int GiveUpMinutes = 30;
    // سفارش زمان شروع پرداخت ندارد؛ فقط سفارش‌های اخیر دوباره بررسی می‌شوند
    private const int OrderLookbackDays = 2;
    private const int BatchSize = 200;

    private readonly AppDbContext _db;
    private readonly PaymentService _payments;
    private readonly BookingService _bookings;
    private readonly WalletService _wallets;
    private readonly OrderService _orders;

    public PaymentReconciliationService(
        AppDbContext db, PaymentService payments, BookingService bookings,
        WalletService wallets, OrderService orders)
    {
        _db = db;
        _payments = payments;
        _bookings = bookings;
        _wallets = wallets;
        _orders = orders;
    }

    public async Task<int> ReconcileStaleAsync(CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-StaleMinutes);
        var processed = 0;

        processed += await ReconcileBookingPaymentsAsync(cutoff, ct);
        processed += await ReconcileMatchPaymentsAsync(cutoff, ct);
        processed += await ReconcileWalletTopUpsAsync(cutoff, ct);
        processed += await ReconcileOrdersAsync(cutoff, ct);
        return processed;
    }

    private static DateTime GiveUpCutoff() => DateTime.UtcNow.AddMinutes(-GiveUpMinutes);

    private async Task<int> ReconcileBookingPaymentsAsync(DateTime cutoff, CancellationToken ct)
    {
        var items = await _db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Pending && p.Authority != null && p.Authority != "" && p.CreatedAt <= cutoff)
            .OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.Authority, p.Amount, p.CreatedAt })
            .Take(BatchSize).ToListAsync(ct);

        var processed = 0;
        foreach (var item in items)
        {
            var verified = await _payments.VerifyAsync(item.Authority!, item.Amount, ct);
            if (verified.Error == "NETWORK" || (!verified.Success && item.CreatedAt > GiveUpCutoff())) continue;

            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var payment = await _db.Payments.FirstOrDefaultAsync(p => p.Id == item.Id, ct);
            if (payment is not null && payment.Status == PaymentStatus.Pending && payment.Authority == item.Authority)
            {
                if (verified.Success) await _bookings.OnBookingPaymentVerifiedAsync(payment, verified.RefId, ct);
                else payment.Status = PaymentStatus.Failed;
                await _db.SaveChangesAsync(ct);
                processed++;
            }
            await tx.CommitAsync(ct);
        }
        return processed;
    }

    private async Task<int> ReconcileMatchPaymentsAsync(DateTime cutoff, CancellationToken ct)
    {
        var items = await _db.MatchPayments.AsNoTracking()
            .Where(p => p.Status == MatchPaymentStatus.Pending && p.Authority != null && p.Authority != "" && p.CreatedAt <= cutoff)
            .OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.Authority, p.Amount, p.CreatedAt })
            .Take(BatchSize).ToListAsync(ct);

        var processed = 0;
        foreach (var item in items)
        {
            var verified = await _payments.VerifyAsync(item.Authority!, item.Amount, ct);
            if (verified.Error == "NETWORK" || (!verified.Success && item.CreatedAt > GiveUpCutoff())) continue;

            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var payment = await _db.MatchPayments.FirstOrDefaultAsync(p => p.Id == item.Id, ct);
            if (payment is not null && payment.Status == MatchPaymentStatus.Pending && payment.Authority == item.Authority)
            {
                if (verified.Success) await _bookings.OnMatchPaymentVerifiedAsync(payment, verified.RefId, ct);
                else payment.Status = MatchPaymentStatus.Failed;
                await _db.SaveChangesAsync(ct);
                processed++;
            }
            await tx.CommitAsync(ct);
        }
        return processed;
    }

    private async Task<int> ReconcileWalletTopUpsAsync(DateTime cutoff, CancellationToken ct)
    {
        var items = await _db.WalletTopUps.AsNoTracking()
            .Where(t => t.Status == TopUpStatus.Pending && t.Authority != null && t.Authority != "" && t.CreatedAt <= cutoff)
            .OrderBy(t => t.Id)
            .Select(t => new { t.Id, t.Authority, t.Amount, t.CreatedAt })
            .Take(BatchSize).ToListAsync(ct);

        var processed = 0;
        foreach (var item in items)
        {
            var verified = await _payments.VerifyAsync(item.Authority!, item.Amount, ct);
            if (verified.Error == "NETWORK" || (!verified.Success && item.CreatedAt > GiveUpCutoff())) continue;

            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var topUp = await _db.WalletTopUps.FirstOrDefaultAsync(t => t.Id == item.Id, ct);
            if (topUp is not null && topUp.Status == TopUpStatus.Pending && topUp.Authority == item.Authority)
            {
                if (verified.Success) await _wallets.SettleTopUpAsync(topUp, verified.RefId, ct);
                else topUp.Status = TopUpStatus.Failed;
                await _db.SaveChangesAsync(ct);
                processed++;
            }
            await tx.CommitAsync(ct);
        }
        return processed;
    }

    private async Task<int> ReconcileOrdersAsync(DateTime cutoff, CancellationToken ct)
    {
        var oldest = DateTime.UtcNow.AddDays(-OrderLookbackDays);
        var items = await _db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Pending && o.Authority != null && o.Authority != "" && o.CreatedAt <= cutoff && o.CreatedAt >= oldest)
            .OrderByDescending(o => o.Id)
            .Select(o => new { o.Id, o.Authority, o.TotalAmount })
            .Take(BatchSize).ToListAsync(ct);

        var processed = 0;
        foreach (var item in items)
        {
            var verified = await _payments.VerifyAsync(item.Authority!, item.TotalAmount, ct);
            // Authority پاک نمی‌شود: کاربر ممکن است هنوز در درگاه باشد و callback باید سفارش را پیدا کند
            if (!verified.Success) continue;

            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == item.Id, ct);
            if (order is not null && order.Status == OrderStatus.Pending && order.Authority == item.Authority)
            {
                await _orders.SettlePaidAsync(order, verified.RefId, ct);
                await _db.SaveChangesAsync(ct);
                processed++;
            }
            await tx.CommitAsync(ct);
        }
        return processed;
    }
}

public class PaymentReconciliationWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PaymentReconciliationWorker> _log;

    public PaymentReconciliationWorker(IServiceScopeFactory scopeFactory, ILogger<PaymentReconciliationWorker> log)
    {
        _scopeFactory = scopeFactory;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<PaymentReconciliationService>();
                await service.ReconcileStaleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "PaymentReconciliationWorker failed");
            }
        }
    }
}
