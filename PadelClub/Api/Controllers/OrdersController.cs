using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Api;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;

namespace PadelClub.Controllers;

public record OrderItemDto(int ProductId, string Name, int Quantity, decimal UnitPrice);
public record OrderDto(int Id, OrderStatus Status, decimal TotalAmount, string? DeliveryAddress, DateTime CreatedAt,
    DateTime? PaidAt, List<OrderItemDto> Items);
public record OrderPayResultDto(string Status, string? RedirectUrl);

public sealed class OrderLineDto
{
    public int ProductId { get; set; }
    [Range(1, 20)] public int Quantity { get; set; } = 1;
}

public sealed class OrderCreateDto
{
    [Required, MinLength(1), MaxLength(20)] public List<OrderLineDto> Items { get; set; } = new();
    [Required, MaxLength(500)] public string DeliveryAddress { get; set; } = null!;
}

public sealed class OrderPayDto
{
    // فقط Wallet یا Gateway؛ سفارش پرداخت ترکیبی ندارد
    public PaymentMethod Method { get; set; } = PaymentMethod.Gateway;
}

[Route("api/orders")]
public class OrdersController : ApiControllerBase
{
    private readonly WalletService _wallets;
    private readonly PaymentService _payments;
    private readonly OrderService _orders;

    public OrdersController(AppDbContext db, WalletService wallets, PaymentService payments, OrderService orders) : base(db)
    {
        _wallets = wallets; _payments = payments; _orders = orders;
    }

    [HttpPost]
    public async Task<ActionResult<OrderDto>> Create(OrderCreateDto dto, CancellationToken ct)
    {
        var ids = dto.Items.Select(i => i.ProductId).Distinct().ToList();
        if (ids.Count != dto.Items.Count) return Error(400, "DUPLICATE_ITEMS", "هر محصول فقط یک بار در سفارش بیاید");

        var products = await Db.Products.AsNoTracking().Where(p => ids.Contains(p.Id) && p.IsActive).ToListAsync(ct);
        if (products.Count != ids.Count) return Error(400, "INVALID_PRODUCT", "یکی از محصولات معتبر نیست");

        // هر سفارش از یک فروشنده است (یک باشگاه یا خود پلتفرم)
        if (products.Select(p => p.ClubId).Distinct().Count() > 1)
            return Error(400, "MIXED_SELLERS", "محصولات باید از یک فروشنده باشند");

        foreach (var line in dto.Items)
            if (products.First(p => p.Id == line.ProductId).StockQuantity < line.Quantity)
                return Error(409, "OUT_OF_STOCK", "موجودی یکی از محصولات کافی نیست");

        var order = new Order
        {
            UserId = CurrentUserId, ClubId = products[0].ClubId, Status = OrderStatus.Pending,
            DeliveryAddress = dto.DeliveryAddress.Trim(), CreatedAt = DateTime.UtcNow
        };
        foreach (var line in dto.Items)
        {
            var p = products.First(x => x.Id == line.ProductId);
            order.Items.Add(new OrderItem { ProductId = p.Id, Quantity = line.Quantity, UnitPrice = p.Price, TotalPrice = p.Price * line.Quantity });
        }
        order.TotalAmount = order.Items.Sum(i => i.TotalPrice);

        Db.Orders.Add(order);
        await Db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = order.Id }, await LoadAsync(order.Id, ct));
    }

    [HttpGet("mine")]
    public async Task<List<OrderDto>> Mine(CancellationToken ct)
    {
        var uid = CurrentUserId;
        return await Project(Db.Orders.AsNoTracking().Where(o => o.UserId == uid)).OrderByDescending(o => o.Id).Take(100).ToListAsync(ct);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDto>> Get(int id, CancellationToken ct)
    {
        var uid = CurrentUserId;
        var order = await Db.Orders.AsNoTracking().Where(o => o.Id == id).Select(o => new { o.UserId, o.ClubId }).FirstOrDefaultAsync(ct);
        if (order is null || (order.UserId != uid && !IsAdmin && !await IsSellerAsync(order.ClubId, ct))) return NotFound();
        var dto = await LoadAsync(id, ct);
        return dto is null ? NotFound() : dto;
    }

    // ---------- پرداخت ----------
    [HttpPost("{id:int}/pay")]
    public async Task<ActionResult<OrderPayResultDto>> Pay(int id, OrderPayDto dto, CancellationToken ct)
    {
        if (dto.Method == PaymentMethod.Mixed) return Error(400, "MIXED_NOT_SUPPORTED", "پرداخت ترکیبی برای سفارش پشتیبانی نمی‌شود");

        var uid = CurrentUserId;
        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.UserId == uid, ct);
        if (order is null) return NotFound();
        if (order.Status != OrderStatus.Pending) return Error(409, "INVALID_STATE", "این سفارش قابل پرداخت نیست");

        if (dto.Method == PaymentMethod.Wallet)
        {
            var wallet = await _wallets.GetOrCreateAsync(uid, ct);
            if (!_wallets.TryDebit(wallet, order.TotalAmount, LedgerEntryType.OrderPayment, "Order", order.Id, null, "پرداخت سفارش"))
                return Error(402, "INSUFFICIENT_BALANCE", "موجودی کیف پول کافی نیست");

            order.Gateway = "Wallet";
            var ok = await _orders.SettlePaidAsync(order, null, ct);    // موجودی کم نبود؟ در غیر این صورت خودش برمی‌گرداند
            await tx.CommitAsync(ct);
            return ok ? new OrderPayResultDto("Paid", null) : Error(409, "OUT_OF_STOCK", "موجودی تمام شد؛ مبلغ به کیف پول برگشت");
        }

        var req = await _payments.RequestAsync(order.TotalAmount, $"سفارش #{order.Id}", ct);
        if (!req.Success) return Error(502, "GATEWAY_ERROR", req.Error ?? "خطا در اتصال به درگاه");

        order.Gateway = _payments.GatewayName;
        order.Authority = req.Authority;
        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new OrderPayResultDto("RedirectToGateway", req.PaymentUrl);
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var uid = CurrentUserId;
        var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.UserId == uid, ct);
        if (order is null) return NotFound();
        if (order.Status != OrderStatus.Pending) return Error(409, "INVALID_STATE", "فقط سفارش پرداخت‌نشده قابل لغو است");

        order.Status = OrderStatus.Cancelled;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- فروشنده / ادمین ----------
    [HttpPost("{id:int}/deliver"), Authorize(Roles = "ClubOwner,Staff,Admin,SuperAdmin")]
    public async Task<IActionResult> Deliver(int id, CancellationToken ct)
    {
        var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return NotFound();
        if (!IsAdmin && !await IsSellerAsync(order.ClubId, ct)) return Error(403, "FORBIDDEN", "این سفارش متعلق به باشگاه شما نیست");
        if (order.Status != OrderStatus.Paid) return Error(409, "INVALID_STATE", "فقط سفارش پرداخت‌شده قابل تحویل است");

        order.Status = OrderStatus.Delivered;
        Notifier.Add(Db, order.UserId, NotificationType.Order, "تحویل سفارش", $"سفارش #{order.Id} تحویل داده شد");
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // بازپرداخت سفارش پرداخت‌شده و تحویل‌نشده: موجودی برمی‌گردد و مبلغ به کیف پول
    [HttpPost("{id:int}/refund"), Authorize(Roles = "Admin,SuperAdmin")]
    public async Task<IActionResult> Refund(int id, CancellationToken ct)
    {
        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return NotFound();
        if (order.Status != OrderStatus.Paid) return Error(409, "INVALID_STATE", "فقط سفارش پرداخت‌شده و تحویل‌نشده قابل بازپرداخت است");

        var items = await Db.OrderItems.Where(i => i.OrderId == id).ToListAsync(ct);
        var productIds = items.Select(i => i.ProductId).ToList();
        var products = await Db.Products.Where(p => productIds.Contains(p.Id)).ToListAsync(ct);
        foreach (var i in items) products.First(p => p.Id == i.ProductId).StockQuantity += i.Quantity;

        await _orders.RefundToWalletAsync(order, "بازپرداخت سفارش", ct);
        order.Status = OrderStatus.Refunded;

        try
        {
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { return Error(409, "CONCURRENT_UPDATE", "موجودی همزمان تغییر کرد؛ دوباره تلاش کنید"); }
        return NoContent();
    }

    private async Task<bool> IsSellerAsync(int? clubId, CancellationToken ct)
    {
        if (clubId is null) return false;
        var uid = CurrentUserId;
        return await Db.Clubs.AnyAsync(c => c.Id == clubId && c.RentalOwnerProfile.UserId == uid, ct)
               || await Db.ClubStaffs.AnyAsync(s => s.ClubId == clubId && s.UserId == uid && s.IsActive, ct);
    }

    private async Task<OrderDto?> LoadAsync(int id, CancellationToken ct)
        => await Project(Db.Orders.AsNoTracking().Where(o => o.Id == id)).FirstOrDefaultAsync(ct);

    private IQueryable<OrderDto> Project(IQueryable<Order> query)
        => query.Select(o => new OrderDto(o.Id, o.Status, o.TotalAmount, o.DeliveryAddress, o.CreatedAt, o.PaidAt,
            Db.OrderItems.Where(i => i.OrderId == o.Id).Select(i => new OrderItemDto(i.ProductId, i.Product.Name, i.Quantity, i.UnitPrice)).ToList()));
}
