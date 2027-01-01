using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Enums;
using PadelClub.Entities;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/orders")]
public class OrdersController : ApiControllerBase
{
    private readonly WalletService _wallets;
    private readonly PaymentService _payments;
    private readonly OrderService _orders;
    private readonly PaymentGatewayFactory _factory;
    private readonly PaymentOptions _options;
    private readonly IdempotencyService _idempotency;

    public OrdersController(AppDbContext db, WalletService wallets, PaymentService payments, OrderService orders,
        PaymentGatewayFactory factory, Microsoft.Extensions.Options.IOptions<PaymentOptions> options,
        IdempotencyService idempotency) : base(db)
    {
        _wallets = wallets; _payments = payments; _orders = orders; _factory = factory; _options = options.Value;
        _idempotency = idempotency;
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
        => await MineQuery(CurrentUserId).ToListAsync(ct);

    [NonAction]
    public IQueryable<OrderDto> MineQuery(int userId)
        => Project(Db.Orders.AsNoTracking().Where(o => o.UserId == userId)
            .OrderByDescending(o => o.Id).Take(100));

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
    public async Task<ActionResult<OrderPayResultDto>> Pay(int id, OrderPayDto dto, CancellationToken ct,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey)
    {
        var outcome = await _idempotency.BeginAsync(CurrentUserId, $"order-pay:{id}", idempotencyKey,
            IdempotencyService.HashPayload(dto), ct);
        if (outcome.IsReplay) return IdempotencyService.ReplayResult(outcome.ReplayStatus!.Value, outcome.ReplayBody!);
        if (outcome.TooLong) return Error(400, "IDEMPOTENCY_KEY_TOO_LONG", "کلید Idempotency بیش از حد طولانی است");
        if (outcome.Conflict) return Error(409, "IDEMPOTENCY_KEY_CONFLICT", "این کلید Idempotency قبلاً با دادهٔ متفاوت استفاده شده است");

        var payResult = await PayCoreAsync(id, dto, ct);
        if (payResult.Value is { } okResult && outcome.Claim is not null)
            await _idempotency.CompleteAsync(outcome.Claim, 200, okResult, ct);
        return payResult;
    }

    private async Task<ActionResult<OrderPayResultDto>> PayCoreAsync(int id, OrderPayDto dto, CancellationToken ct)
    {
        if (dto.Method == PaymentMethod.Mixed) return Error(400, "MIXED_NOT_SUPPORTED", "پرداخت ترکیبی برای سفارش پشتیبانی نمی‌شود");

        var uid = CurrentUserId;
        if (dto.Method == PaymentMethod.Wallet)
        {
            await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.UserId == uid, ct);
            if (order is null) return NotFound();
            if (order.Status != OrderStatus.Pending) return Error(409, "INVALID_STATE", "این سفارش قابل پرداخت نیست");
            if (HasActivePendingAuthority(order)) return Error(409, "PAYMENT_IN_PROGRESS", "پرداخت درگاهی این سفارش در جریان است");
            var validation = await _orders.ValidateForPaymentAsync(order, ct);
            if (!validation.Ok) return Error(validation.Status, validation.Code!, validation.Message!);

            var wallet = await _wallets.GetOrCreateAsync(uid, ct);
            if (!_wallets.TryDebit(wallet, order.TotalAmount, LedgerEntryType.OrderPayment, "Order", order.Id, null, "پرداخت سفارش"))
                return Error(402, "INSUFFICIENT_BALANCE", "موجودی کیف پول کافی نیست");

            order.Gateway = "Wallet";
            bool ok;
            try
            {
                ok = await _orders.SettlePaidAsync(order, null, ct);    // موجودی کم نبود؟ در غیر این صورت خودش برمی‌گرداند
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Error(409, "CONCURRENT_UPDATE", "سفارش هم‌زمان تغییر کرد؛ دوباره تلاش کنید");
            }
            return ok ? new OrderPayResultDto("Paid", null) : Error(409, "OUT_OF_STOCK", "موجودی تمام شد؛ مبلغ به کیف پول برگشت");
        }

        // برای درگاه، ابتدا سفارش با یک Authority موقت رزرو می‌شود تا درخواست هم‌زمان/تکراری
        // Authority قبلی را بازنویسی نکند. تماس HTTP درگاه بیرون از تراکنش دیتابیس انجام می‌شود.
        var placeholder = $"pending:{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}:{Guid.NewGuid():N}";
        decimal amount;
        await using (var claimTx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.UserId == uid, ct);
            if (order is null) return NotFound();
            if (order.Status != OrderStatus.Pending) return Error(409, "INVALID_STATE", "این سفارش قابل پرداخت نیست");
            if (HasActivePendingAuthority(order))
                return Error(409, "PAYMENT_IN_PROGRESS", "پرداخت این سفارش قبلاً شروع شده است");
            var validation = await _orders.ValidateForPaymentAsync(order, ct);
            if (!validation.Ok) return Error(validation.Status, validation.Code!, validation.Message!);

            amount = order.TotalAmount;
            await _orders.RefreshHoldsForGatewayAsync(order, ct);
            order.Authority = placeholder;
            try
            {
                await Db.SaveChangesAsync(ct);
                await claimTx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Error(409, "CONCURRENT_UPDATE", "سفارش هم‌زمان تغییر کرد؛ دوباره تلاش کنید");
            }
        }

        // انتخاب درگاه پس از رزرو؛ خطای درگاه نامعتبر، رزرو را آزاد می‌کند
        IPaymentGateway gateway;
        try
        {
            gateway = _factory.Resolve(dto.Gateway, isProduction: false);
        }
        catch (InvalidOperationException)
        {
            await ClearPendingAuthorityAsync(id, uid, placeholder, ct);
            return Error(400, "INVALID_GATEWAY", "درگاه پرداخت انتخابی معتبر نیست");
        }
        await using (var claimTx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.UserId == uid, ct);
            if (order is null) return NotFound();
            if (order.Status != OrderStatus.Pending) return Error(409, "INVALID_STATE", "این سفارش قابل پرداخت نیست");
            if (HasActivePendingAuthority(order))
                return Error(409, "PAYMENT_IN_PROGRESS", "پرداخت این سفارش قبلاً شروع شده است");
            var validation = await _orders.ValidateForPaymentAsync(order, ct);
            if (!validation.Ok) return Error(validation.Status, validation.Code!, validation.Message!);

            amount = order.TotalAmount;
            await _orders.RefreshHoldsForGatewayAsync(order, ct);
            order.Gateway = gateway.Name;
            order.Authority = placeholder;
            try
            {
                await Db.SaveChangesAsync(ct);
                await claimTx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Error(409, "CONCURRENT_UPDATE", "سفارش هم‌زمان تغییر کرد؛ دوباره تلاش کنید");
            }
        }

        var req = await gateway.RequestAsync(amount, $"سفارش #{id}", _options.CallbackUrl, ct);
        if (!req.Success)
        {
            await ClearPendingAuthorityAsync(id, uid, placeholder, ct);
            return Error(502, "GATEWAY_ERROR", req.Error ?? "خطا در اتصال به درگاه");
        }

        await using (var saveTx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            Db.ChangeTracker.Clear();
            var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.UserId == uid, ct);
            if (order is null || order.Status != OrderStatus.Pending || order.Authority != placeholder)
            {
                await saveTx.RollbackAsync(ct);
                return Error(409, "CONCURRENT_UPDATE", "سفارش هم‌زمان تغییر کرد؛ برای پیگیری به پشتیبانی اطلاع دهید");
            }
            order.Gateway = gateway.Name;
            order.Authority = req.Authority;
            try
            {
                await Db.SaveChangesAsync(ct);
                await saveTx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Error(409, "CONCURRENT_UPDATE", "سفارش هم‌زمان تغییر کرد؛ برای پیگیری به پشتیبانی اطلاع دهید");
            }
        }
        return new OrderPayResultDto("RedirectToGateway", req.PaymentUrl);
    }

    // روش‌های پرداخت فعال برای کاربر: کیف پول + درگاه‌های ثبت‌شده
    [HttpGet("payment-methods")]
    public async Task<ActionResult<List<PaymentMethodDto>>> PaymentMethods(CancellationToken ct)
    {
        var methods = new List<PaymentMethodDto>
        {
            new("Wallet", "کیف پول", true)
        };
        await Task.CompletedTask;
        foreach (var key in _factory.AvailableKeys(isProduction: false))
        {
            var cfg = _options.Providers.TryGetValue(key, out var c) ? c : null;
            methods.Add(new PaymentMethodDto(key, cfg?.DisplayName is { Length: > 0 } dn ? dn : key,
                cfg is null || cfg.Enabled));
        }
        return Ok(methods);
    }

    private static bool HasActivePendingAuthority(Order order)
    {
        if (string.IsNullOrEmpty(order.Authority)) return false;
        if (!order.Authority.StartsWith("pending:")) return true;
        var parts = order.Authority.Split(':', 3);
        return parts.Length == 3 && long.TryParse(parts[1], out var unix)
            && DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime.AddMinutes(5) > DateTime.UtcNow;
    }

    private async Task ClearPendingAuthorityAsync(int orderId, int userId, string placeholder, CancellationToken ct)
    {
        try
        {
            await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            Db.ChangeTracker.Clear();
            var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId, ct);
            if (order is not null && order.Status == OrderStatus.Pending && order.Authority == placeholder)
            {
                order.Authority = null;
                order.Gateway = null;
                await Db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { /* درخواست بعدی وضعیت را همگام می‌کند */ }
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var uid = CurrentUserId;
        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.UserId == uid, ct);
        if (order is null) return NotFound();
        if (order.Status != OrderStatus.Pending) return Error(409, "INVALID_STATE", "فقط سفارش پرداخت‌نشده قابل لغو است");
        if (HasActivePendingAuthority(order)) return Error(409, "PAYMENT_IN_PROGRESS", "پرداخت این سفارش در جریان است");

        order.Status = OrderStatus.Cancelled;
        await _orders.ReleaseCourtHoldsAsync(order, CourtBookingStatus.CancelledByUser, ct);
        try
        {
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error(409, "CONCURRENT_UPDATE", "سفارش هم‌زمان تغییر کرد؛ دوباره تلاش کنید");
        }
        return NoContent();
    }

    // ---------- فروشنده / ادمین ----------
    [HttpPost("{id:int}/deliver"), Authorize(Policy = Policies.ClubOperations)]
    public async Task<IActionResult> Deliver(int id, CancellationToken ct)
    {
        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return NotFound();
        if (!IsAdmin && !await IsSellerAsync(order.ClubId, ct)) return Error(403, "FORBIDDEN", "این سفارش متعلق به باشگاه شما نیست");
        if (order.Status != OrderStatus.Paid) return Error(409, "INVALID_STATE", "فقط سفارش پرداخت‌شده قابل تحویل است");

        order.Status = OrderStatus.Delivered;
        Notifier.Add(Db, order.UserId, NotificationType.Order, "تحویل سفارش", $"سفارش #{order.Id} تحویل داده شد");
        try
        {
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error(409, "CONCURRENT_UPDATE", "وضعیت سفارش هم‌زمان تغییر کرد؛ دوباره تلاش کنید");
        }
        return NoContent();
    }

    // بازپرداخت سفارش پرداخت‌شده و تحویل‌نشده: موجودی برمی‌گردد و مبلغ به کیف پول
    [HttpPost("{id:int}/refund"), Authorize(Policy = Policies.AdminOnly)]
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
        await _orders.ReleaseCourtHoldsAsync(order, CourtBookingStatus.CancelledByAdmin, ct);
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
            Db.OrderItems.Where(i => i.OrderId == o.Id).Select(i => new OrderItemDto(i.ProductId, i.Product.Name, i.Quantity, i.UnitPrice)).ToList(),
            Db.OrderCourtSlots.Where(s => s.OrderId == o.Id)
                .Select(s => new OrderCourtSlotDto(s.CourtId, s.Court.Name, s.CourtBookingId, s.StartTime, s.EndTime, s.Price)).ToList()));
}
