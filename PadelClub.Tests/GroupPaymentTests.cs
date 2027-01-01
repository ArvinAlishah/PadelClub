using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PadelClub.Data;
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
        // ۱۰۰ تومان بین ۳ نفر: ۳۳.۳۴ + ۳۳.۳۳ + ۳۳.۳۳ = ۱۰۰.۰۰
        var shares = GroupPaymentService.SplitEqual(100m, 3);
        Assert.Equal(3, shares.Count);
        Assert.Equal(100m, shares.Sum());
        Assert.Equal(33.34m, shares[0]);
        Assert.Equal(33.33m, shares[1]);

        // ۱۰۱.۱۱ بین ۴ نفر
        var shares2 = GroupPaymentService.SplitEqual(101.11m, 4);
        Assert.Equal(101.11m, shares2.Sum());
        Assert.All(shares2, s => Assert.True(s > 0));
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
