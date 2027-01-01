using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PadelClub.Common;
using PadelClub.Controllers;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

// پوشش شکاف‌های B6 تا B9:
// B6 علاقه‌مندی‌ها، B7 جزئیات دفتر و رسید پرداخت، B8 صفحه‌بندی رزروها، B9 اعلان‌های اجتماعی
public class SocialGapsTests
{
    private static readonly DateTime Now = new(2027, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private sealed class FixedOffsetClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static T WithUser<T>(T controller, int userId) where T : ControllerBase
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")),
                TraceIdentifier = "test-trace"
            }
        };
        return controller;
    }

    private static IActionResult AsResult(object result)
    {
        if (result is IActionResult i) return i;
        var inner = result.GetType().GetProperty("Result")!.GetValue(result);
        return inner as IActionResult ?? Assert.IsType<IActionResult>(inner);
    }

    private static ObjectResult Object(object result)
        => Assert.IsType<ObjectResult>(AsResult(result));

    private static int Status(object result)
        => Object(result).StatusCode ?? 0;

    private static string ErrorCode(object result)
        => (string)Assert.IsType<ProblemDetails>(Object(result).Value).Extensions["code"]!;

    private static T Value<T>(object result)
    {
        var asResult = AsResult(result);
        if (asResult is OkObjectResult ok && ok.Value is T okValue) return okValue;
        return Assert.IsType<T>(Object(result).Value);
    }

    private static async Task<PlayerProfile> ProfileOf(TestAppDbContext db, int profileId)
        => await db.PlayerProfiles.AsNoTracking().FirstAsync(p => p.Id == profileId);

    // ---------- B6 Favorites ----------

    [Fact]
    public async Task Favorite_add_remove_is_idempotent_and_404_for_missing_club()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(new DateTimeOffset(Now));
        var favorites = new FavoriteService(db, clock);
        var seed = Seed.Club(db, Now.Date);
        var profileId = seed.PlayerAProfileId;

        // club ناموجود: 404
        var missing = await favorites.AddClubAsync(profileId, 999999);
        Assert.Equal(404, missing.Status);
        Assert.Equal("CLUB_NOT_FOUND", missing.Code);

        var put = await favorites.AddClubAsync(profileId, seed.ClubId);
        Assert.True(put.Ok);

        // PUT دوباره: idempotent (بدون خطا، بدون ردیف تکراری)
        var putAgain = await favorites.AddClubAsync(profileId, seed.ClubId);
        Assert.True(putAgain.Ok);
        Assert.Equal(1, await db.PlayerFavorites.CountAsync(f => f.PlayerProfileId == profileId && f.ClubId == seed.ClubId));

        var list = await favorites.ListAsync(profileId, null, new PageQueryDto { Page = 1, PageSize = 10 });
        Assert.Equal(1, list.TotalCount);
        Assert.Equal("club", list.Items[0].Type);
        Assert.Equal(seed.ClubId, list.Items[0].ClubId);

        // فیلتر type=court خالی برمی‌گرداند
        var courtList = await favorites.ListAsync(profileId, "court", new PageQueryDto { Page = 1, PageSize = 10 });
        Assert.Equal(0, courtList.TotalCount);

        // DELETE idempotent: حذف دوباره هم موفق است
        var del = await favorites.RemoveClubAsync(profileId, seed.ClubId);
        Assert.True(del.Ok);
        var delAgain = await favorites.RemoveClubAsync(profileId, seed.ClubId);
        Assert.True(delAgain.Ok);
        Assert.Equal(0, await db.PlayerFavorites.CountAsync(f => f.PlayerProfileId == profileId));
    }

    [Fact]
    public async Task Favorite_court_unique_and_type_filter()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(new DateTimeOffset(Now));
        var favorites = new FavoriteService(db, clock);
        var seed = Seed.Club(db, Now.Date);
        var profileId = seed.PlayerAProfileId;

        // court ناموجود: 404
        var missing = await favorites.AddCourtAsync(profileId, 999999);
        Assert.Equal(404, missing.Status);
        Assert.Equal("COURT_NOT_FOUND", missing.Code);

        var put = await favorites.AddCourtAsync(profileId, seed.CourtId);
        Assert.True(put.Ok);
        var putAgain = await favorites.AddCourtAsync(profileId, seed.CourtId);
        Assert.True(putAgain.Ok);
        Assert.Equal(1, await db.PlayerFavorites.CountAsync(f => f.PlayerProfileId == profileId && f.CourtId == seed.CourtId));

        var list = await favorites.ListAsync(profileId, "court", new PageQueryDto { Page = 1, PageSize = 10 });
        Assert.Equal(1, list.TotalCount);
        Assert.Equal(seed.CourtId, list.Items[0].CourtId);
        Assert.Null(list.Items[0].ClubId);
    }

    [Fact]
    public async Task Favorites_of_other_users_are_not_listed()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(new DateTimeOffset(Now));
        var favorites = new FavoriteService(db, clock);
        var seed = Seed.Club(db, Now.Date);

        await favorites.AddClubAsync(seed.PlayerAProfileId, seed.ClubId);

        var listB = await favorites.ListAsync(seed.PlayerBProfileId, null, new PageQueryDto { Page = 1, PageSize = 10 });
        Assert.Equal(0, listB.TotalCount);
    }

    // ---------- B7 Wallet transaction detail + Payment receipt ----------

    [Fact]
    public async Task Wallet_ledger_detail_is_owner_scoped()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var wallets = new WalletService(db);
        var seed = Seed.Club(db, Now.Date);
        var userA = (await ProfileOf(db, seed.PlayerAProfileId)).UserId;
        var userB = (await ProfileOf(db, seed.PlayerBProfileId)).UserId;

        // در شبیه‌سازی SQLite مقدار RowVersion سمت کلاینت لازم است (در SQL Server سمت دیتابیس تولید می‌شود)
        var walletA = new Wallet { UserId = userA, Balance = 0m, RowVersion = new byte[8], CreatedAt = Now };
        var walletB = new Wallet { UserId = userB, Balance = 0m, RowVersion = new byte[8], CreatedAt = Now };
        db.Wallets.AddRange(walletA, walletB);
        db.Wallets.Add(walletA);
        db.LedgerEntries.Add(new LedgerEntry
        {
            Wallet = walletA,
            Type = LedgerEntryType.TopUp,
            Direction = LedgerDirection.Credit,
            Amount = 150000m,
            BalanceAfter = 150000m,
            Description = "شارژ تستی",
            CreatedAt = Now
        });
        await db.SaveChangesAsync();
        var entry = await db.LedgerEntries.FirstAsync(l => l.WalletId == walletA.Id);

        var ctrlA = WithUser(new WalletController(db, wallets,
            new PaymentService(new FakeGateway(), Options.Create(new PaymentOptions()))), userA);
        var ok = Value<LedgerEntryDetailDto>(await ctrlA.LedgerDetail(entry.Id, CancellationToken.None));
        Assert.Equal(entry.Id, ok.Id);
        Assert.Equal(150000m, ok.Amount);

        // کاربر دیگر: 404 نه 403
        var ctrlB = WithUser(new WalletController(db, wallets,
            new PaymentService(new FakeGateway(), Options.Create(new PaymentOptions()))), userB);
        var foreign = await ctrlB.LedgerDetail(entry.Id, CancellationToken.None);
        Assert.Equal(404, Status(foreign));
        Assert.Equal("LEDGER_NOT_FOUND", ErrorCode(foreign));

        // شناسه ناموجود: 404
        var missing = await ctrlA.LedgerDetail(999999, CancellationToken.None);
        Assert.Equal(404, Status(missing));
    }

    private static PaymentsController MakePaymentsController(TestAppDbContext db)
        => new(db,
            new PaymentService(new FakeGateway(), Options.Create(new PaymentOptions())),
            new BookingService(db, new SlotService(db), new WalletService(db),
                new PaymentService(new FakeGateway(), Options.Create(new PaymentOptions()))),
            new WalletService(db),
            new OrderService(db, new WalletService(db)),
            new PaymentOrchestrator(db, new PaymentGatewayFactory(
                new IPaymentGateway[] { new FakeGateway() }, Options.Create(new PaymentOptions())),
                NullLogger<PaymentOrchestrator>.Instance));

    [Fact]
    public async Task Payment_receipt_is_owner_scoped_and_has_no_secrets()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var userA = (await ProfileOf(db, seed.PlayerAProfileId)).UserId;
        var userB = (await ProfileOf(db, seed.PlayerBProfileId)).UserId;

        var order = new Order
        {
            UserId = userA,
            TotalAmount = 100000m,
            Status = OrderStatus.Paid,
            DeliveryAddress = "آدرس تست",
            CreatedAt = Now,
            RowVersion = new byte[8]
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        var tx = new PaymentTransaction
        {
            Kind = PaymentTransactionKind.Order,
            ReferenceId = order.Id,
            Gateway = "zarinpal",
            Authority = "A0000000000000000000000000000000Test",
            Amount = 100000m,
            Status = PaymentTransactionStatus.Success,
            TrackingCode = "TR-12345",
            CreatedAt = Now,
            VerifiedAt = Now
        };
        db.PaymentTransactions.Add(tx);
        await db.SaveChangesAsync();

        var ctrlA = WithUser(MakePaymentsController(db), userA);
        var receipt = Value<PaymentReceiptDto>(await ctrlA.Receipt(tx.Id, CancellationToken.None));
        Assert.Equal(tx.Id, receipt.PaymentId);
        Assert.Equal("TR-12345", receipt.ReferenceCode);
        Assert.Equal("zarinpal", receipt.GatewayKey);
        Assert.Equal(100000m, receipt.AmountToman);
        Assert.Equal("Order", receipt.EntityType);
        Assert.Equal(order.Id, receipt.EntityId);
        Assert.Equal("Success", receipt.Status);
        Assert.NotNull(receipt.VerifiedAt);

        // هیچ راز درگاهی (Authority و محتوای callback) در رسید نیست
        var json = System.Text.Json.JsonSerializer.Serialize(receipt);
        Assert.DoesNotContain("Authority", json);
        Assert.DoesNotContain(tx.Authority!, json);
        Assert.DoesNotContain("Callback", json);

        // کاربر دیگر: 404
        var ctrlB = WithUser(MakePaymentsController(db), userB);
        var foreign = await ctrlB.Receipt(tx.Id, CancellationToken.None);
        Assert.Equal(404, Status(foreign));
        Assert.Equal("PAYMENT_NOT_FOUND", ErrorCode(foreign));

        // ناموجود: 404
        var missing = await ctrlA.Receipt(999999, CancellationToken.None);
        Assert.Equal(404, Status(missing));
    }

    // ---------- B8 Booking pagination ----------

    [Fact]
    public async Task Bookings_mine_is_paged_with_bounds_and_status_filter()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(new DateTimeOffset(Now));
        var queries = new BookingQueryService(db, clock);
        var seed = Seed.Club(db, Now.Date);
        var profileId = seed.PlayerAProfileId;
        var otherProfileId = seed.PlayerBProfileId;

        var dayStart = Now.Date.AddDays(1);
        for (var i = 0; i < 7; i++)
        {
            var start = Seed.SlotStartUtc(dayStart, 8 + i);
            var slot = new CourtTimeSlot
            {
                CourtId = seed.CourtId,
                StartTime = start,
                EndTime = start.AddHours(1),
                Status = CourtSlotStatus.Available
            };
            db.CourtTimeSlots.Add(slot);
            await db.SaveChangesAsync();
            db.CourtBookings.Add(new CourtBooking
            {
                CourtTimeSlotId = slot.Id,
                BookerPlayerProfileId = profileId,
                TotalPrice = 1_000_000m,
                MinimumRequiredPayment = 500_000m,
                PaymentMode = BookingPaymentMode.FullPayment,
                Status = i % 2 == 0 ? CourtBookingStatus.Confirmed : CourtBookingStatus.PendingPayment,
                CreatedAt = Now.AddMinutes(-i)
            });
            await db.SaveChangesAsync();
        }
        var otherStart = Seed.SlotStartUtc(dayStart, 20);
        var otherSlot = new CourtTimeSlot
        {
            CourtId = seed.CourtId,
            StartTime = otherStart,
            EndTime = otherStart.AddHours(1),
            Status = CourtSlotStatus.Available
        };
        db.CourtTimeSlots.Add(otherSlot);
        await db.SaveChangesAsync();
        db.CourtBookings.Add(new CourtBooking
        {
            CourtTimeSlotId = otherSlot.Id,
            BookerPlayerProfileId = otherProfileId,
            TotalPrice = 1_000_000m,
            MinimumRequiredPayment = 500_000m,
            PaymentMode = BookingPaymentMode.FullPayment,
            Status = CourtBookingStatus.Confirmed,
            CreatedAt = Now
        });
        await db.SaveChangesAsync();

        // صفحهٔ ۱ با اندازهٔ ۳: سه ردیف از ۷ رزرو خودِ کاربر
        var page1 = await queries.MineAsync(profileId, 1, 3, null, CancellationToken.None);
        Assert.Equal(7, page1.Total);
        Assert.Equal(3, page1.Items.Count);
        Assert.Equal(1, page1.Page);
        Assert.Equal(3, page1.PageSize);

        var page3 = await queries.MineAsync(profileId, 3, 3, null, CancellationToken.None);
        Assert.Equal(1, page3.Items.Count);

        var beyond = await queries.MineAsync(profileId, 9, 3, null, CancellationToken.None);
        Assert.Empty(beyond.Items);

        // صفحه/اندازهٔ نامعتبر: clamp به ۱ و سقف ۵۰
        var clamped = await queries.MineAsync(profileId, 0, 999, null, CancellationToken.None);
        Assert.Equal(1, clamped.Page);
        Assert.Equal(7, clamped.Total);
        Assert.True(clamped.PageSize <= 50);

        // فیلتر وضعیت: فقط رزروهای Confirmed کاربر
        var confirmed = await queries.MineAsync(profileId, 1, 50, CourtBookingStatus.Confirmed, CancellationToken.None);
        Assert.Equal(4, confirmed.Total);
        Assert.All(confirmed.Items, bk => Assert.Equal(CourtBookingStatus.Confirmed, bk.Status));
    }

    // ---------- B9 Social notifications ----------

    [Fact]
    public async Task Follow_creates_notification_without_self_notify()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(new DateTimeOffset(Now));
        var follows = new FollowService(db, clock);
        var seed = Seed.Club(db, Now.Date);
        var a = seed.PlayerAProfileId;
        var b = seed.PlayerBProfileId;

        var follow = await follows.FollowAsync(a, b);
        Assert.True(follow.Ok);

        var notif = await db.Notifications.SingleAsync(n => n.Type == NotificationType.Follow);
        var targetUser = (await ProfileOf(db, b)).UserId;
        var followerUser = (await ProfileOf(db, a)).UserId;
        Assert.Equal(targetUser, notif.UserId); // به هدف ارسال شده نه دنبال‌کننده
        Assert.NotEqual(followerUser, notif.UserId);

        // خود-دنبال‌کردن: نه اعلان و نه ردیف
        var self = await follows.FollowAsync(a, a);
        Assert.False(self.Ok);
        Assert.Equal(1, await db.Notifications.CountAsync(n => n.Type == NotificationType.Follow));
    }

    [Fact]
    public async Task Private_follow_request_and_accept_send_request_and_accepted_notifications()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(new DateTimeOffset(Now));
        var follows = new FollowService(db, clock);
        var seed = Seed.Club(db, Now.Date);
        var a = seed.PlayerAProfileId;
        var b = seed.PlayerBProfileId;

        var target = await db.PlayerProfiles.FirstAsync(p => p.Id == b);
        target.IsPrivate = true;
        await db.SaveChangesAsync();

        // درخواست دنبال
        var request = await follows.FollowAsync(a, b);
        Assert.True(request.Ok);
        var targetUser = (await ProfileOf(db, b)).UserId;
        var requestNotif = await db.Notifications.SingleAsync(n => n.Type == NotificationType.FollowRequest);
        Assert.Equal(targetUser, requestNotif.UserId);

        // پذیرش درخواست توسط b
        var accept = await follows.AcceptFollowRequestAsync(b, a);
        Assert.True(accept.Ok);
        var followerUser = (await ProfileOf(db, a)).UserId;
        var acceptedNotif = await db.Notifications.SingleAsync(n => n.Type == NotificationType.FollowAccepted);
        Assert.Equal(followerUser, acceptedNotif.UserId); // به درخواست‌دهنده
        Assert.NotEqual(targetUser, acceptedNotif.UserId);
    }

    [Fact]
    public async Task Post_like_and_comment_notify_author_but_not_self()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(new DateTimeOffset(Now));
        var likes = new LikeService(db, clock);
        var comments = new CommentService(db, clock);
        var seed = Seed.Club(db, Now.Date);
        var author = seed.PlayerAProfileId;
        var liker = seed.PlayerBProfileId;

        var post = new Post
        {
            AuthorProfileId = author,
            Caption = "پست تستی",
            MediaType = PostMediaType.None,
            CreatedAt = Now,
            UpdatedAt = Now,
            IsActive = true
        };
        db.Posts.Add(post);
        await db.SaveChangesAsync();

        // لایک توسط دیگران: اعلان به نویسنده
        var like = await likes.LikeAsync(liker, post.Id);
        Assert.True(like.Ok);
        var authorUser = (await ProfileOf(db, author)).UserId;
        var likerUser = (await ProfileOf(db, liker)).UserId;
        var likeNotif = await db.Notifications.SingleAsync(n => n.Type == NotificationType.PostLike);
        Assert.Equal(authorUser, likeNotif.UserId);
        Assert.NotEqual(likerUser, likeNotif.UserId);

        // لایک خود نویسنده: اعلان جدید ایجاد نمی‌کند
        var selfLike = await likes.LikeAsync(author, post.Id);
        Assert.True(selfLike.Ok);
        Assert.Equal(1, await db.Notifications.CountAsync(n => n.Type == NotificationType.PostLike));

        // دیدگاه توسط دیگران: اعلان به نویسنده
        var comment = await comments.AddAsync(liker, post.Id, new CreateCommentDto("دیدگاه تستی"));
        Assert.True(comment.Ok);
        var commentNotif = await db.Notifications.SingleAsync(n => n.Type == NotificationType.PostComment);
        Assert.Equal(authorUser, commentNotif.UserId);

        // دیدگاه خود نویسنده: بدون اعلان
        var selfComment = await comments.AddAsync(author, post.Id, new CreateCommentDto("دیدگاه خودم"));
        Assert.True(selfComment.Ok);
        Assert.Equal(1, await db.Notifications.CountAsync(n => n.Type == NotificationType.PostComment));
    }
}
