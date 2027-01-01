using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Services;

// رزرو موجودی محصول در پنجرهٔ پرداخت درگاهی؛ انقضا با HoldExpiryWorker آزاد می‌شود
public class InventoryReservationService
{
    private readonly AppDbContext _db;
    private readonly ILogger<InventoryReservationService> _log;
    private readonly PaymentOptions _options;

    public InventoryReservationService(AppDbContext db, ILogger<InventoryReservationService> log,
        IOptions<PaymentOptions>? options = null)
    {
        _db = db;
        _log = log;
        _options = options?.Value ?? new PaymentOptions();
    }

    // رزرو برای سفارش با مصالح موجود؛ اگر موجودی کمتر باشد 409 برمی‌گردد
    public async Task<ServiceResult<bool>> ReserveForOrderAsync(Order order, IReadOnlyCollection<OrderItem> items, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var expiresAt = now.AddMinutes(_options.InventoryReservationExpiryMinutes);
        foreach (var item in items)
        {
            _db.InventoryReservations.Add(new InventoryReservation
            {
                OrderId = order.Id,
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                Status = InventoryReservationStatus.Active,
                ExpiresAt = expiresAt,
                CreatedAt = now
            });
        }
        await _db.SaveChangesAsync(ct);
        return ServiceResult<bool>.Success(true);
    }

    public async Task<ServiceResult<bool>> ConsumeForOrderAsync(int orderId, CancellationToken ct)
    {
        var reservations = await _db.InventoryReservations
            .Where(r => r.OrderId == orderId && r.Status == InventoryReservationStatus.Active)
            .ToListAsync(ct);
        foreach (var r in reservations)
            r.Status = InventoryReservationStatus.Consumed;
        await _db.SaveChangesAsync(ct);
        return ServiceResult<bool>.Success(true);
    }

    public async Task<ServiceResult<bool>> ReleaseForOrderAsync(int orderId, CancellationToken ct)
    {
        var reservations = await _db.InventoryReservations
            .Where(r => r.OrderId == orderId && r.Status == InventoryReservationStatus.Active)
            .ToListAsync(ct);
        foreach (var r in reservations)
            r.Status = InventoryReservationStatus.Released;
        await _db.SaveChangesAsync(ct);
        return ServiceResult<bool>.Success(true);
    }

    // آزادسازی رزروهای منقضی؛ سفارش‌های هنوز Pending به Expired می‌روند
    public async Task<int> ExpireDueAsync(CancellationToken ct)
    {
        var due = await _db.InventoryReservations
            .Include(r => r.Order)
            .Where(r => r.Status == InventoryReservationStatus.Active && r.ExpiresAt <= DateTime.UtcNow)
            .ToListAsync(ct);
        if (due.Count == 0) return 0;

        var orderIds = due.Select(r => r.OrderId).Distinct().ToList();
        foreach (var r in due)
            r.Status = InventoryReservationStatus.Released;

        var staleOrders = await _db.Orders
            .Where(o => orderIds.Contains(o.Id) && (o.Status == OrderStatus.Pending || o.Status == OrderStatus.PartiallyPaid))
            .ToListAsync(ct);
        foreach (var o in staleOrders)
        {
            o.Status = OrderStatus.Expired;
            o.Authority = null;
        }

        await _db.SaveChangesAsync(ct);
        _log.LogInformation("Released {Count} inventory reservations for {Orders} expired orders", due.Count, staleOrders.Count);
        return due.Count;
    }
}
