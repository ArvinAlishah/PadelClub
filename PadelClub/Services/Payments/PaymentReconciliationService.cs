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
    private const int BatchSize = 200;
    private const int PendingPlaceholderMinutes = 5;

    private static int _bookingCursor;
    private static int _matchCursor;
    private static int _topUpCursor;
    private static int _orderCursor;

    private static bool IsFreshPlaceholder(string authority, DateTime utcNow)
    {
        if (!authority.StartsWith("pending:")) return false;
        var second = authority.Split(':', 3);
        return second.Length == 3 && long.TryParse(second[1], out var unix)
            && DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime.AddMinutes(PendingPlaceholderMinutes) > utcNow;
    }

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

    private async Task<int> ReconcileBookingPaymentsAsync(DateTime cutoff, CancellationToken ct)
    {
        var items = await _db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Pending && p.Authority != null && p.Authority != "" && p.CreatedAt <= cutoff && p.Id > _bookingCursor)
            .OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.Authority, p.Amount })
            .Take(BatchSize).ToListAsync(ct);
        if (items.Count == 0 && _bookingCursor != 0)
        {
            _bookingCursor = 0;
            items = await _db.Payments.AsNoTracking()
                .Where(p => p.Status == PaymentStatus.Pending && p.Authority != null && p.Authority != "" && p.CreatedAt <= cutoff)
                .OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.Authority, p.Amount })
                .Take(BatchSize).ToListAsync(ct);
        }
        if (items.Count > 0) _bookingCursor = items[^1].Id;

        var processed = 0;
        foreach (var item in items)
        {
            var verified = await _payments.VerifyAsync(item.Authority!, item.Amount, ct);
            if (verified.Error == "NETWORK") continue;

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
            .Where(p => p.Status == MatchPaymentStatus.Pending && p.Authority != null && p.Authority != "" && p.CreatedAt <= cutoff && p.Id > _matchCursor)
            .OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.Authority, p.Amount })
            .Take(BatchSize).ToListAsync(ct);
        if (items.Count == 0 && _matchCursor != 0)
        {
            _matchCursor = 0;
            items = await _db.MatchPayments.AsNoTracking()
                .Where(p => p.Status == MatchPaymentStatus.Pending && p.Authority != null && p.Authority != "" && p.CreatedAt <= cutoff)
                .OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.Authority, p.Amount })
                .Take(BatchSize).ToListAsync(ct);
        }
        if (items.Count > 0) _matchCursor = items[^1].Id;

        var processed = 0;
        foreach (var item in items)
        {
            var verified = await _payments.VerifyAsync(item.Authority!, item.Amount, ct);
            if (verified.Error == "NETWORK") continue;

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
            .Where(t => t.Status == TopUpStatus.Pending && t.Authority != null && t.Authority != "" && t.CreatedAt <= cutoff && t.Id > _topUpCursor)
            .OrderBy(t => t.Id)
            .Select(t => new { t.Id, t.Authority, t.Amount })
            .Take(BatchSize).ToListAsync(ct);
        if (items.Count == 0 && _topUpCursor != 0)
        {
            _topUpCursor = 0;
            items = await _db.WalletTopUps.AsNoTracking()
                .Where(t => t.Status == TopUpStatus.Pending && t.Authority != null && t.Authority != "" && t.CreatedAt <= cutoff)
                .OrderBy(t => t.Id)
                .Select(t => new { t.Id, t.Authority, t.Amount })
                .Take(BatchSize).ToListAsync(ct);
        }
        if (items.Count > 0) _topUpCursor = items[^1].Id;

        var processed = 0;
        foreach (var item in items)
        {
            var verified = await _payments.VerifyAsync(item.Authority!, item.Amount, ct);
            if (verified.Error == "NETWORK") continue;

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
        var items = await _db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Pending && o.Authority != null && o.Authority != "" && o.CreatedAt <= cutoff && o.Id > _orderCursor)
            .OrderBy(o => o.Id)
            .Select(o => new { o.Id, o.Authority, o.TotalAmount })
            .Take(BatchSize).ToListAsync(ct);
        if (items.Count == 0 && _orderCursor != 0)
        {
            _orderCursor = 0;
            items = await _db.Orders.AsNoTracking()
                .Where(o => o.Status == OrderStatus.Pending && o.Authority != null && o.Authority != "" && o.CreatedAt <= cutoff)
                .OrderBy(o => o.Id)
                .Select(o => new { o.Id, o.Authority, o.TotalAmount })
                .Take(BatchSize).ToListAsync(ct);
        }
        if (items.Count > 0) _orderCursor = items[^1].Id;

        var processed = 0;
        foreach (var item in items)
        {
            var authority = item.Authority!;
            if (authority.StartsWith("pending:"))
            {
                if (IsFreshPlaceholder(authority, DateTime.UtcNow)) continue;
                _db.ChangeTracker.Clear();
                await using var clearTx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var pendingOrder = await _db.Orders.FirstOrDefaultAsync(o => o.Id == item.Id, ct);
                if (pendingOrder is not null && pendingOrder.Status == OrderStatus.Pending && pendingOrder.Authority == authority)
                {
                    pendingOrder.Authority = null;
                    pendingOrder.Gateway = null;
                    await _db.SaveChangesAsync(ct);
                    processed++;
                }
                await clearTx.CommitAsync(ct);
                continue;
            }

            var verified = await _payments.VerifyAsync(authority, item.TotalAmount, ct);
            if (verified.Error == "NETWORK") continue;

            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == item.Id, ct);
            if (order is not null && order.Status == OrderStatus.Pending && order.Authority == item.Authority)
            {
                if (verified.Success) await _orders.SettlePaidAsync(order, verified.RefId, ct);
                else { order.Authority = null; order.Gateway = null; }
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
    private static readonly SemaphoreSlim InstanceGate = new(1, 1);
    private const string WorkerLockResource = "padelclub:payment-reconciliation-worker";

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
            if (!await InstanceGate.WaitAsync(0, stoppingToken))
                continue;

            try
            {
                using var lockScope = _scopeFactory.CreateScope();
                var lockDb = lockScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var distributedLock = await DatabaseAppLock.TryAcquireSessionAsync(lockDb, WorkerLockResource, stoppingToken);
                if (distributedLock is null)
                {
                    _log.LogDebug("Another instance is running PaymentReconciliationWorker; skipping this tick");
                    continue;
                }

                await using (distributedLock)
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<PaymentReconciliationService>();
                    await service.ReconcileStaleAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "PaymentReconciliationWorker failed");
            }
            finally
            {
                InstanceGate.Release();
            }
        }
    }
}
