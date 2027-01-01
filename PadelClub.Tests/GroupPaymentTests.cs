using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using System.Reflection;
using System.Security.Claims;
using PadelClub.Data;
using PadelClub.Controllers;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

// پرداخت گروهی، رزرو موجودی و تقسیم دقیق سهم‌ها
public class GroupPaymentTests
{
    private static GroupPaymentService Svc(TestAppDbContext db, WalletService wallets)
        => new(db, wallets, NullLogger<GroupPaymentService>.Instance);

    [Fact]
    public void Equal_split_rounding_shares_sum_exactly_to_total()
    {
        // ۱۰۰٬۰۰۰ تومان بین ۳ نفر: ۳۳٬۳۳۴ + ۳۳٬۳۳۳ + ۳۳٬۳۳۳ (باقی‌مانده به نفرات اول)
        var shares = GroupPaymentService.SplitEqual(100_000m, 3);
        Assert.Equal(3, shares.Count);
        Assert.Equal(100_000m, shares.Sum());
        Assert.Equal(33_334m, shares[0]);
        Assert.Equal(33_333m, shares[1]);
        Assert.Equal(33_333m, shares[2]);

        // ۱۰۰٬۰۰۱ بین ۳ نفر: ۳۳٬۳۳۴ + ۳۳٬۳۳۴ + ۳۳٬۳۳۳
        var shares2 = GroupPaymentService.SplitEqual(100_001m, 3);
        Assert.Equal(100_001m, shares2.Sum());
        Assert.Equal(33_334m, shares2[0]);
        Assert.Equal(33_334m, shares2[1]);
        Assert.Equal(33_333m, shares2[2]);

        // تقسیم دقیق بدون باقی‌مانده
        var shares3 = GroupPaymentService.SplitEqual(90m, 2);
        Assert.Equal([45m, 45m], shares3);
    }

    [Fact]
    public void Equal_split_rejects_fractional_toman_total()
    {
        Assert.Throws<ArgumentException>(() => GroupPaymentService.SplitEqual(100.50m, 3));
    }

    [Fact]
    public void ToRial_accepts_whole_rial_and_rejects_fraction()
    {
        var method = typeof(ZarinpalGateway).GetMethod("ToRial",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);

        // ۱۰۰ تومان = ۱٬۰۰۰ ریال (مثل سلوک فعلی)
        Assert.Equal(1000L, method!.Invoke(null, [100m]));

        // ۱۰۰.۰۵ تومان = ۱٬۰۰۰.۵ ریال؛ نباید بی‌صدا قطع شود
        Assert.Throws<TargetInvocationException>(
            () => method!.Invoke(null, [100.05m]));
    }

    [Fact]
    public async Task Create_equal_group_payment_splits_total_across_participants()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var creator = await NewUserAsync(db, "09130000001");
        var p2 = await NewUserAsync(db, "09130000002");
        var order = await NewPendingOrderAsync(db, creator.Id, 200m);

        var svc = Svc(db, new WalletService(db));
        var result = await svc.CreateAsync(creator.Id, new CreateGroupPaymentDto
        {
            OrderId = order.Id,
            SplitType = GroupPaymentSplitType.Equal,
            ParticipantUserIds = [p2.Id]
        }, default);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(2, result.Value.Participants.Count);
        Assert.Equal(200m, result.Value.Participants.Sum(p => p.ShareAmount));
        Assert.All(result.Value.Participants, p => Assert.Equal("Pending", p.Status));
        Assert.Equal(GroupPaymentStatus.Pending, (await db.GroupPayments.SingleAsync()).Status);
    }

    [Fact]
    public async Task Custom_split_must_sum_exactly_to_order_total()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var creator = await NewUserAsync(db, "09130000011");
        var p2 = await NewUserAsync(db, "09130000012");
        var order = await NewPendingOrderAsync(db, creator.Id, 150m);

        var svc = Svc(db, new WalletService(db));
        var bad = await svc.CreateAsync(creator.Id, new CreateGroupPaymentDto
        {
            OrderId = order.Id,
            SplitType = GroupPaymentSplitType.Custom,
            ParticipantUserIds = [p2.Id],
            CustomShares = new Dictionary<int, decimal> { [creator.Id] = 100m, [p2.Id] = 40m }
        }, default);
        Assert.False(bad.Ok);
        Assert.Equal("SHARES_MISMATCH", bad.Code);

        var good = await svc.CreateAsync(creator.Id, new CreateGroupPaymentDto
        {
            OrderId = order.Id,
            SplitType = GroupPaymentSplitType.Custom,
            ParticipantUserIds = [p2.Id],
            CustomShares = new Dictionary<int, decimal> { [creator.Id] = 100m, [p2.Id] = 50m }
        }, default);
        Assert.True(good.Ok, good.Message);
        Assert.Equal(150m, good.Value.Participants.Sum(p => p.ShareAmount));
    }

    [Fact]
    public async Task Settle_share_is_idempotent_and_completes_group_when_all_paid()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var creator = await NewUserAsync(db, "09130000021");
        var order = await NewPendingOrderAsync(db, creator.Id, 100m);

        var svc = Svc(db, new WalletService(db));
        var created = await svc.CreateAsync(creator.Id, new CreateGroupPaymentDto
        {
            OrderId = order.Id,
            SplitType = GroupPaymentSplitType.Equal,
            ParticipantUserIds = [creator.Id]
        }, default);
        Assert.True(created.Ok, created.Message);

        var first = await svc.SettleShareAsync(created.Value.Id, creator.Id, "Sandbox", "auth-1", "TRX-1", default);
        Assert.True(first.Ok, first.Message);
        Assert.Equal(GroupPaymentStatus.Completed, (await db.GroupPayments.SingleAsync()).Status);

        // تلاش دوباره نباید وضعیت را تغییر دهد یا خطای دیتابیس بدهد
        var again = await svc.SettleShareAsync(created.Value.Id, creator.Id, "Sandbox", "auth-1", "TRX-1", default);
        Assert.False(again.Ok);
        Assert.Equal("SHARE_NOT_PENDING", again.Code);
    }

    [Fact]
    public async Task Expired_group_payment_refunds_paid_shares_to_wallet_once()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var creator = await NewUserAsync(db, "09130000031");
        var p2 = await NewUserAsync(db, "09130000032");
        var order = await NewPendingOrderAsync(db, creator.Id, 120m);

        var wallets = new WalletService(db);
        var svc = Svc(db, wallets);
        var created = await svc.CreateAsync(creator.Id, new CreateGroupPaymentDto
        {
            OrderId = order.Id,
            SplitType = GroupPaymentSplitType.Equal,
            ParticipantUserIds = [p2.Id]
        }, default);
        Assert.True(created.Ok, created.Message);

        // یک سهم پرداخت می‌شود، گروه منقضی می‌شود
        var group = await db.GroupPayments.Include(g => g.Participants).SingleAsync();
        group.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
        await svc.SettleShareAsync(group.Id, p2.Id, "Sandbox", "auth-x", "TRX-X", default);

        await svc.ExpireDueAsync(default);

        var expired = await db.GroupPayments.Include(g => g.Participants).SingleAsync();
        Assert.Equal(GroupPaymentStatus.Expired, expired.Status);
        var refunded = expired.Participants.Single(p => p.UserId == p2.Id);
        Assert.Equal(GroupShareStatus.Refunded, refunded.Status);

        // کیف پول p2 دقیقاً یک بار شارژ شده
        var wallet = await db.Wallets.SingleAsync(w => w.UserId == p2.Id);
        Assert.Equal(refunded.ShareAmount, wallet.Balance);
        var refundEntries = await db.LedgerEntries.CountAsync(l => l.WalletId == wallet.Id && l.Type == LedgerEntryType.Refund);
        Assert.Equal(1, refundEntries);

        // سفارش هم منقضی شده
        Assert.Equal(OrderStatus.Expired, (await db.Orders.SingleAsync(o => o.Id == order.Id)).Status);
    }

    [Fact]
    public async Task Inventory_reservation_expiry_releases_stock_and_expires_order()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var creator = await NewUserAsync(db, "09130000041");
        var order = await NewPendingOrderAsync(db, creator.Id, 80m);

        var reservations = new InventoryReservationService(db, NullLogger<InventoryReservationService>.Instance);
        var items = await db.OrderItems.Where(i => i.OrderId == order.Id).ToListAsync();
        await reservations.ReserveForOrderAsync(order, items, default);
        Assert.Single(await db.InventoryReservations.Where(r => r.OrderId == order.Id && r.Status == InventoryReservationStatus.Active).ToListAsync());

        // مصرف در پرداخت موفق
        await reservations.ConsumeForOrderAsync(order.Id, default);
        Assert.Single(await db.InventoryReservations.Where(r => r.Status == InventoryReservationStatus.Consumed).ToListAsync());

        // رزرو جدید منقضی می‌شود
        var order2 = await NewPendingOrderAsync(db, creator.Id, 60m);
        await reservations.ReserveForOrderAsync(order2, await db.OrderItems.Where(i => i.OrderId == order2.Id).ToListAsync(), default);
        var active = await db.InventoryReservations.Where(r => r.OrderId == order2.Id).SingleAsync();
        active.ExpiresAt = DateTime.UtcNow.AddMinutes(-5);
        await db.SaveChangesAsync();

        await reservations.ExpireDueAsync(default);
        Assert.Equal(InventoryReservationStatus.Released, (await db.InventoryReservations.SingleAsync(r => r.OrderId == order2.Id)).Status);
        Assert.Equal(OrderStatus.Expired, (await db.Orders.SingleAsync(o => o.Id == order2.Id)).Status);
    }

    [Fact]
    public async Task Creator_only_can_cancel_and_paid_share_is_refunded()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var creator = await NewUserAsync(db, "09130000051");
        var p2 = await NewUserAsync(db, "09130000052");
        var order = await NewPendingOrderAsync(db, creator.Id, 90m);

        var wallets = new WalletService(db);
        var svc = Svc(db, wallets);
        var created = await svc.CreateAsync(creator.Id, new CreateGroupPaymentDto
        {
            OrderId = order.Id,
            SplitType = GroupPaymentSplitType.Equal,
            ParticipantUserIds = [p2.Id]
        }, default);
        Assert.True(created.Ok, created.Message);

        // غیرسازنده نمی‌تواند لغو کند
        var forbidden = await svc.CancelAsync(created.Value.Id, p2.Id, default);
        Assert.False(forbidden.Ok);
        Assert.Equal(403, forbidden.Status);

        await svc.SettleShareAsync(created.Value.Id, p2.Id, "Sandbox", "auth-c", "TRX-C", default);
        var cancelled = await svc.CancelAsync(created.Value.Id, creator.Id, default);
        Assert.True(cancelled.Ok, cancelled.Message);
        Assert.Equal(GroupPaymentStatus.Cancelled, (await db.GroupPayments.SingleAsync()).Status);

        var wallet = await db.Wallets.SingleAsync(w => w.UserId == p2.Id);
        Assert.Equal(45m, wallet.Balance);
    }

    // ---------- BE-PAY-FIX-01 ----------

    [Fact]
    public async Task Invite_token_lookup_scopes_by_order_and_token_and_hides_participants()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var creator = await NewUserAsync(db, "09130000061");
        var p2 = await NewUserAsync(db, "09130000062");
        var order = await NewPendingOrderAsync(db, creator.Id, 100m);

        var svc = Svc(db, new WalletService(db));
        var created = await svc.CreateAsync(creator.Id, new CreateGroupPaymentDto
        {
            OrderId = order.Id, SplitType = GroupPaymentSplitType.Equal, ParticipantUserIds = [p2.Id]
        }, default);
        Assert.True(created.Ok, created.Message);

        var token = (await db.GroupPayments.SingleAsync()).InvitationToken;

        // توکن معتبر: فقط خلاصهٔ بدون PII
        var ok = await svc.GetByTokenAsync(order.Id, token, null, default);
        Assert.True(ok.Ok, ok.Message);
        Assert.Equal(100m, ok.Value.TotalAmount);
        Assert.Equal(1, ok.Value.ItemCount); // سفارش یک قلم با تعداد ۱
        Assert.Null(ok.Value.MyShareAmount); // بدون ورود

        // توکن درست با orderId غلط → 404
        var wrongOrder = await svc.GetByTokenAsync(order.Id + 1, token, null, default);
        Assert.False(wrongOrder.Ok);
        Assert.Equal(404, wrongOrder.Status);

        // توکن ناشناس → 404
        var unknown = await svc.GetByTokenAsync(order.Id, "no-such-token", null, default);
        Assert.False(unknown.Ok);
        Assert.Equal(404, unknown.Status);

        // توکن منقضی → 410
        var group = await db.GroupPayments.SingleAsync();
        group.TokenExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
        var expiredToken = await svc.GetByTokenAsync(order.Id, token, null, default);
        Assert.False(expiredToken.Ok);
        Assert.Equal(410, expiredToken.Status);
    }

    [Fact]
    public async Task Expired_group_returns_410_on_token_lookup_and_share_pay_even_after_worker_marks_expired()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var creator = await NewUserAsync(db, "09130000071");
        var order = await NewPendingOrderAsync(db, creator.Id, 90m);

        var svc = Svc(db, new WalletService(db));
        var created = await svc.CreateAsync(creator.Id, new CreateGroupPaymentDto
        {
            OrderId = order.Id, SplitType = GroupPaymentSplitType.Equal, ParticipantUserIds = [creator.Id]
        }, default);
        Assert.True(created.Ok, created.Message);

        // با ورود کاربر (سازنده = تنها شرکت‌کننده؛ CreatorAsync او را در participantها می‌آورد)
        // سهم او کل مبلغ است
        var seen = await svc.GetByTokenAsync(order.Id, (await db.GroupPayments.SingleAsync()).InvitationToken, creator.Id, default);
        Assert.True(seen.Ok, seen.Message);
        Assert.Equal(90m, seen.Value.MyShareAmount);
        Assert.Equal("Pending", seen.Value.MyShareStatus);

        // گروه را موقتاً به گذشته می‌بریم تا کارر آن را منقضی کند
        var groupRow = await db.GroupPayments.SingleAsync();
        groupRow.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();

        // کارر منقضی می‌کند
        await svc.ExpireDueAsync(default);
        Assert.Equal(GroupPaymentStatus.Expired, (await db.GroupPayments.SingleAsync()).Status);

        // lookup توکن بعد از انقضای گروه → 410 (نه 409)
        var token = (await db.GroupPayments.SingleAsync()).InvitationToken;
        var afterWorker = await svc.GetByTokenAsync(order.Id, token, null, default);
        Assert.False(afterWorker.Ok);
        Assert.Equal(410, afterWorker.Status);

        // آغاز پرداخت سهم روی گروه منقضی‌شده توسط کارر → 410
        var pay = await svc.InitiateSharePaymentAsync((await db.GroupPayments.SingleAsync()).Id, creator.Id, "Sandbox", false, default);
        Assert.False(pay.Ok);
        Assert.Equal(410, pay.Status);
        Assert.Equal("GROUP_PAYMENT_EXPIRED", pay.Code);
    }

    [Fact]
    public async Task Nonparticipant_get_of_group_returns_404_not_403()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var creator = await NewUserAsync(db, "09130000081");
        var outsider = await NewUserAsync(db, "09130000082");
        var order = await NewPendingOrderAsync(db, creator.Id, 80m);

        var svc = Svc(db, new WalletService(db));
        var created = await svc.CreateAsync(creator.Id, new CreateGroupPaymentDto
        {
            OrderId = order.Id, SplitType = GroupPaymentSplitType.Equal, ParticipantUserIds = [creator.Id]
        }, default);
        Assert.True(created.Ok, created.Message);

        var forbidden = await svc.GetForUserAsync(created.Value.Id, outsider.Id, default);
        Assert.False(forbidden.Ok);
        Assert.Equal(404, forbidden.Status); // قبلاً 403 بود؛ وجود سفارش خصوصی لو نمی‌رود

        // سازنده هنوز دسترسی دارد
        var owner = await svc.GetForUserAsync(created.Value.Id, creator.Id, default);
        Assert.True(owner.Ok, owner.Message);
    }

    [Fact]
    public async Task RefreshHoldsForGateway_renews_court_hold_and_inventory_reservation_together()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var creator = await NewUserAsync(db, "09130000091");
        var order = await NewPendingOrderAsync(db, creator.Id, 70m);

        var reservations = new InventoryReservationService(db, NullLogger<InventoryReservationService>.Instance);
        await reservations.ReserveForOrderAsync(order,
            await db.OrderItems.Where(i => i.OrderId == order.Id).ToListAsync(), default);
        var reservation = await db.InventoryReservations.SingleAsync(r => r.OrderId == order.Id);
        reservation.ExpiresAt = DateTime.UtcNow.AddMinutes(2); // تقریباً منقضی
        await db.SaveChangesAsync();

        var orders = new OrderService(db, new WalletService(db),
            null, Microsoft.Extensions.Options.Options.Create(new PaymentOptions()));
        await orders.RefreshHoldsForGatewayAsync(order, default);

        // رزرو موجودی به مهلت کامل تمدید شده است
        var renewed = await db.InventoryReservations.SingleAsync(r => r.OrderId == order.Id);
        Assert.True(renewed.ExpiresAt > DateTime.UtcNow.AddMinutes(15),
            $"renewed.ExpiresAt={renewed.ExpiresAt:O}"); // ۲۰ دقیقه پیش‌فرض
    }

    [Fact]
    public async Task Payment_status_endpoint_returns_owner_200_and_foreign_or_missing_404()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var owner = await NewUserAsync(db, "09130000101");
        var stranger = await NewUserAsync(db, "09130000102");
        var order = await NewPendingOrderAsync(db, owner.Id, 120m);

        db.PaymentTransactions.Add(new PaymentTransaction
        {
            Kind = PaymentTransactionKind.Order, ReferenceId = order.Id,
            Gateway = "Sandbox", Amount = 120m, Status = PaymentTransactionStatus.Failed,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        var txId = (await db.PaymentTransactions.SingleAsync()).Id;

        var controller = WithUserPay(MakePaymentsController(db), owner.Id);

        var ok = await controller.GetStatus(txId, default);
        var okValue = Assert.IsType<PaymentStatusDto>(Assert.IsType<OkObjectResult>(ok.Result!).Value);
        Assert.Equal(PaymentTransactionKind.Order.ToString(), okValue.EntityType);
        Assert.Equal(order.Id, okValue.EntityId);
        Assert.Equal(120m, okValue.AmountToman);
        Assert.True(okValue.CanRetry);

        // کاربر دیگر → 404 (نه 403)؛ خطا به‌شکل استاندارد پروژه است
        var strangerController = WithUserPay(MakePaymentsController(db), stranger.Id);
        var foreign = await strangerController.GetStatus(txId, default);
        Assert.Equal(404, Assert.IsType<ObjectResult>(foreign.Result).StatusCode);

        // تراکنش ناموجود → 404
        var missing = await controller.GetStatus(txId + 999, default);
        Assert.Equal(404, Assert.IsType<ObjectResult>(missing.Result).StatusCode);
    }

    private static PaymentsController MakePaymentsController(TestAppDbContext db)
        => new(db,
            new PaymentService(new FakeGateway(), Microsoft.Extensions.Options.Options.Create(new PaymentOptions())),
            new BookingService(db, new SlotService(db), new WalletService(db),
                new PaymentService(new FakeGateway(), Microsoft.Extensions.Options.Options.Create(new PaymentOptions()))),
            new WalletService(db),
            new OrderService(db, new WalletService(db)),
            new PaymentOrchestrator(db, new PaymentGatewayFactory(
                new IPaymentGateway[] { new FakeGateway() },
                Microsoft.Extensions.Options.Options.Create(new PaymentOptions())),
                NullLogger<PaymentOrchestrator>.Instance));

    [Fact]
    public async Task Idempotency_key_on_order_pay_replays_same_result_and_conflicts_on_different_payload()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var owner = await NewUserAsync(db, "09130000111");
        var order = await NewPendingOrderAsync(db, owner.Id, 100m);

        var svc = new IdempotencyService(db);
        var dto = new OrderPayDto { Method = PaymentMethod.Wallet };
        var hash = IdempotencyService.HashPayload(dto);

        var first = await svc.BeginAsync(owner.Id, $"order-pay:{order.Id}", "key-1", hash, default);
        Assert.False(first.IsReplay);
        Assert.NotNull(first.Claim);

        // همان کلید + همان payload → مصرف مجدد بعد از ثبت نتیجه
        await svc.CompleteAsync(first.Claim!, 200, new { ok = true }, default);
        var replay = await svc.BeginAsync(owner.Id, $"order-pay:{order.Id}", "key-1", hash, default);
        Assert.True(replay.IsReplay);
        Assert.Equal(200, replay.ReplayStatus);

        // همان کلید + payload متفاوت → تداخل
        var conflict = await svc.BeginAsync(owner.Id, $"order-pay:{order.Id}", "key-1",
            IdempotencyService.HashPayload(new OrderPayDto { Method = PaymentMethod.Gateway }), default);
        Assert.True(conflict.Conflict);

        // همان کلید برای کاربر دیگر → کلید مستقل است
        var stranger = await NewUserAsync(db, "09130000112");
        var otherUser = await svc.BeginAsync(stranger.Id, $"order-pay:{order.Id}", "key-1", hash, default);
        Assert.False(otherUser.IsReplay);
        Assert.False(otherUser.Conflict);

        // فقط یک رکورد برای صاحب اصلی + یک رکورد برای کاربر دوم
        Assert.Equal(2, await db.IdempotencyRecords.CountAsync());
    }

    [Fact]
    public async Task Idempotency_key_on_checkout_replays_without_second_order()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var owner = await NewUserAsync(db, "09130000121");
        var profile = await NewProfileAsync(db, owner.Id);
        var club = await db.Clubs.FirstAsync();
        var product = await NewProductAsync(db, club.Id, 50m);
        var cart = new Cart { PlayerProfileId = profile.Id, Status = CartStatus.Active, CreatedAt = DateTime.UtcNow };
        db.Carts.Add(cart);
        await db.SaveChangesAsync();
        db.CartItems.Add(new CartItem
        {
            CartId = cart.Id, ProductId = product.Id, ClubId = club.Id, Quantity = 2, QuotedPrice = 50m
        });
        await db.SaveChangesAsync();

        var svc = new IdempotencyService(db);
        var dto = new CheckoutDto { DeliveryAddress = "addr" };
        var hash = IdempotencyService.HashPayload(dto);

        // first claim
        var first = await svc.BeginAsync(owner.Id, "cart-checkout", "co-1", hash, default);
        Assert.NotNull(first.Claim);
        // checkout واقعی یک بار اجرا می‌شود
        var cartService = new CartService(db, new SlotService(db), fixture.Bookings(db), TimeProvider.System);
        var checkout = await cartService.CheckoutAsync(owner.Id, profile.Id, dto, default);
        Assert.True(checkout.Ok, checkout.Message);
        await svc.CompleteAsync(first.Claim!, 201, checkout.Value, default);

        // تلاش دوباره با همان کلید → نتیجهٔ ذخیره‌شده، بدون سفارش دوم
        var replay = await svc.BeginAsync(owner.Id, "cart-checkout", "co-1", hash, default);
        Assert.True(replay.IsReplay);
        Assert.Equal(201, replay.ReplayStatus);
        Assert.Equal(1, await db.Orders.CountAsync(o => o.UserId == owner.Id));
    }

    private static T WithUserPay<T>(T controller, int userId, params string[] roles) where T : ControllerBase
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        controller.ControllerContext.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))
        };
        return controller;
    }

    private static async Task<PlayerProfile> NewProfileAsync(TestAppDbContext db, int userId)
    {
        var profile = new PlayerProfile { UserId = userId };
        db.PlayerProfiles.Add(profile);
        await db.SaveChangesAsync();
        return profile;
    }

    private static async Task<Product> NewProductAsync(TestAppDbContext db, int clubId, decimal price)
    {
        var product = new Product
        {
            Name = "Test Racket",
            Category = ProductCategory.Racket,
            Price = price,
            StockQuantity = 50,
            ClubId = clubId,
            IsActive = true,
            RowVersion = new byte[8]
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    private static async Task<User> NewUserAsync(TestAppDbContext db, string mobile)
    {
        // سید کلاب استان/شهر/کاربر پایه را می‌سازد؛ اگر قبلاً ساخته شده دوباره ساخته نمی‌شود
        if (!await db.Cities.AnyAsync())
            Seed.Club(db, DateTime.UtcNow.Date);
        var city = await db.Cities.FirstAsync();
        var user = Seed.User(db, mobile, city, await db.Provinces.FirstAsync());
        // SQLite ردیف‌نسخهٔ خودکار ندارد؛ کیف پول با RowVersion اولیه ساخته می‌شود
        db.Wallets.Add(new Wallet { UserId = user.Id, Balance = 0m, RowVersion = new byte[8], CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<Order> NewPendingOrderAsync(TestAppDbContext db, int userId, decimal total)
    {
        var club = await db.Clubs.FirstAsync();
        var product = db.Products.FirstOrDefault() ?? await NewProductAsync(db, club.Id, total);
        var order = new Order
        {
            UserId = userId,
            ClubId = club.Id,
            Status = OrderStatus.Pending,
            TotalAmount = total,
            Gateway = "Sandbox",
            Authority = null,
            RowVersion = new byte[8],
            CreatedAt = DateTime.UtcNow
        };
        order.Items.Add(new OrderItem
        {
            ProductId = product.Id,
            Quantity = 1,
            UnitPrice = total,
            TotalPrice = total
        });
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order;
    }
}
