using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PadelClub.Common;
using PadelClub.Controllers;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

// پیش‌نمایش سبک هدر: اعلان‌ها، سبد خرید و خلاصهٔ پروفایل
public class HeaderPreviewTests
{
    private static readonly DateTime Now = new(2027, 1, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly FixedTimeProvider Clock = new(new DateTimeOffset(Now));

    private static T WithUser<T>(T controller, int userId) where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) }, "test"))
            }
        };
        return controller;
    }

    private static T OkValue<T>(ActionResult<T> result)
    {
        var value = result.Result is ObjectResult obj ? obj.Value : result.Value;
        return Assert.IsType<T>(value);
    }

    private static Notification Notice(int userId, NotificationType type, string title, string body,
        DateTime createdAt, bool isRead = false, string? dataJson = null, bool isActive = true)
        => new()
        {
            UserId = userId, Type = type, Channels = NotificationChannel.InApp,
            Title = title, Body = body, DataJson = dataJson,
            IsRead = isRead, IsActive = isActive, CreatedAt = createdAt
        };

    [Fact]
    public async Task Notifications_preview_returns_unread_count_newest_first_and_projected_fields()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var userAId = db.PlayerProfiles.Find(seed.PlayerAProfileId)!.UserId;
        var userBId = db.PlayerProfiles.Find(seed.PlayerBProfileId)!.UserId;

        db.Notifications.AddRange(
            Notice(userAId, NotificationType.BookingConfirmed, "رزرو تأیید شد", new string('ب', 200),
                Now.AddMinutes(-1), dataJson: "{\"bookingId\":42}"),
            Notice(userAId, NotificationType.Follow, "دنبال‌کننده", "علی شما را دنبال کرد",
                Now.AddMinutes(-2), dataJson: "{\"userId\":7}"),
            Notice(userAId, NotificationType.Refund, "بازگشت وجه", "مبلغ برگشت", Now.AddMinutes(-3), isRead: true),
            Notice(userAId, NotificationType.System, "غیرفعال", "x", Now, isActive: false),
            Notice(userBId, NotificationType.System, "کاربر دیگر", "y", Now));
        await db.SaveChangesAsync();

        var controller = WithUser(new NotificationsController(db, Clock), userAId);
        var result = await controller.Preview(5, CancellationToken.None);
        var dto = OkValue(result);

        Assert.Equal(2, dto.UnreadCount);
        Assert.Equal(3, dto.Items.Count);
        Assert.All(dto.Items, i => Assert.NotEqual("کاربر دیگر", i.Title));
        Assert.All(dto.Items, i => Assert.NotEqual("غیرفعال", i.Title));

        var first = dto.Items[0];
        Assert.Equal("رزرو تأیید شد", first.Title);
        Assert.Equal((int)NotificationType.BookingConfirmed, first.Type);
        Assert.Equal("تأیید رزرو", first.TypeText);
        Assert.Equal("booking", first.Icon);
        Assert.Equal(120, first.ShortMessage.Length);
        Assert.EndsWith("…", first.ShortMessage);
        Assert.Equal("/bookings/42", first.TargetUrl);
        Assert.False(first.IsRead);
        Assert.Equal(Now.AddMinutes(-1), first.CreatedAt);

        Assert.Equal("follow", dto.Items[1].Icon);
        Assert.Equal("دنبال‌کننده جدید", dto.Items[1].TypeText);
        Assert.Null(dto.Items[1].TargetUrl);
        Assert.True(dto.Items[2].IsRead);
        Assert.Equal("wallet", dto.Items[2].Icon);
        Assert.Equal("مبلغ برگشت", dto.Items[2].ShortMessage);
    }

    [Fact]
    public async Task Notifications_preview_clamps_limit_between_1_and_5()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var userAId = db.PlayerProfiles.Find(seed.PlayerAProfileId)!.UserId;

        for (var i = 0; i < 7; i++)
            db.Notifications.Add(Notice(userAId, NotificationType.System, $"اعلان {i}", "متن",
                Now.AddMinutes(-i)));
        await db.SaveChangesAsync();

        var controller = WithUser(new NotificationsController(db, Clock), userAId);

        var capped = await controller.Preview(100, CancellationToken.None);
        var cappedDto = OkValue(capped);
        Assert.Equal(5, cappedDto.Items.Count);
        Assert.Equal(7, cappedDto.UnreadCount);
        Assert.Equal("اعلان 0", cappedDto.Items[0].Title);
        Assert.Equal("اعلان 4", cappedDto.Items[4].Title);

        var zero = await controller.Preview(0, CancellationToken.None);
        var zeroDto = OkValue(zero);
        Assert.Single(zeroDto.Items);

        var two = await controller.Preview(2, CancellationToken.None);
        var twoDto = OkValue(two);
        Assert.Equal(2, twoDto.Items.Count);
    }

    [Fact]
    public async Task Notifications_mark_all_read_updates_only_current_user_and_is_exposed_under_both_routes()
    {
        var routes = typeof(NotificationsController)
            .GetMethod(nameof(NotificationsController.MarkAllRead))!
            .GetCustomAttributes(typeof(HttpPostAttribute), false)
            .Cast<HttpPostAttribute>()
            .Select(a => a.Template)
            .ToList();
        Assert.Contains("read-all", routes);
        Assert.Contains("mark-all-read", routes);

        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var userAId = db.PlayerProfiles.Find(seed.PlayerAProfileId)!.UserId;
        var userBId = db.PlayerProfiles.Find(seed.PlayerBProfileId)!.UserId;

        db.Notifications.AddRange(
            Notice(userAId, NotificationType.System, "a1", "x", Now),
            Notice(userAId, NotificationType.System, "a2", "x", Now.AddMinutes(-1)),
            Notice(userBId, NotificationType.System, "b1", "x", Now));
        await db.SaveChangesAsync();

        var controller = WithUser(new NotificationsController(db, Clock), userAId);
        var result = await controller.MarkAllRead(CancellationToken.None);
        Assert.IsType<NoContentResult>(result);

        var userANotifications = await db.Notifications.Where(n => n.UserId == userAId).ToListAsync();
        Assert.All(userANotifications, n => Assert.True(n.IsRead));
        Assert.All(userANotifications, n => Assert.NotNull(n.ReadAt));
        var other = await db.Notifications.SingleAsync(n => n.UserId == userBId);
        Assert.False(other.IsRead);
    }

    [Fact]
    public async Task Cart_header_preview_scopes_user_limits_items_and_totals()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var userAId = db.PlayerProfiles.Find(seed.PlayerAProfileId)!.UserId;

        var p1 = new Product { ClubId = seed.ClubId, Name = "راکت یک", ImageUrl = "/img/1.png", Category = ProductCategory.Racket, Price = 500_000m, StockQuantity = 10, IsActive = true, RowVersion = new byte[8] };
        var p2 = new Product { ClubId = seed.ClubId, Name = "توپ دو", ImageUrl = "/img/2.png", Category = ProductCategory.Ball, Price = 300_000m, StockQuantity = 10, IsActive = true, RowVersion = new byte[8] };
        var p3 = new Product { ClubId = seed.ClubId, Name = "محصول سه", ImageUrl = "/img/3.png", Category = ProductCategory.Accessory, Price = 100_000m, StockQuantity = 10, IsActive = true, RowVersion = new byte[8] };
        var p4 = new Product { ClubId = seed.ClubId, Name = "محصول چهار", ImageUrl = "/img/4.png", Category = ProductCategory.Accessory, Price = 150_000m, StockQuantity = 10, IsActive = true, RowVersion = new byte[8] };
        db.Products.AddRange(p1, p2, p3, p4);
        await db.SaveChangesAsync();

        var slotStart = Now.Date.AddHours(10);
        var cartA = new Cart { PlayerProfileId = seed.PlayerAProfileId, Status = CartStatus.Active, CreatedAt = Now };
        cartA.Items.Add(new CartItem { ProductId = p1.Id, Quantity = 1, QuotedPrice = 500_000m });
        cartA.Items.Add(new CartItem { ProductId = p2.Id, Quantity = 2, QuotedPrice = 300_000m });
        cartA.Items.Add(new CartItem { CourtId = seed.CourtId, StartTime = slotStart, EndTime = slotStart.AddHours(1), Quantity = 1, QuotedPrice = 1_000_000m });
        cartA.Items.Add(new CartItem { ProductId = p3.Id, Quantity = 1, QuotedPrice = 100_000m });
        cartA.Items.Add(new CartItem { ProductId = p4.Id, Quantity = 1, QuotedPrice = 150_000m });
        db.Carts.Add(cartA);

        var cartB = new Cart { PlayerProfileId = seed.PlayerBProfileId, Status = CartStatus.Active, CreatedAt = Now };
        cartB.Items.Add(new CartItem { ProductId = p1.Id, Quantity = 1, QuotedPrice = 9_999_999m });
        db.Carts.Add(cartB);
        await db.SaveChangesAsync();

        var service = new CartService(db, new SlotService(db), fixture.Bookings(db), Clock);
        var controller = WithUser(new CartController(db, service, new IdempotencyService(db)), userAId);
        var result = await controller.HeaderPreview(CancellationToken.None);
        var dto = Assert.IsType<CartHeaderPreviewDto>(Assert.IsType<OkObjectResult>(result.Result).Value);

        Assert.Equal(6, dto.ItemCount);
        Assert.Equal(1_000_000m + 500_000m + 600_000m + 100_000m + 150_000m, dto.SubtotalAmount);
        Assert.Equal(4, dto.Items.Count);
        Assert.Equal("محصول چهار", dto.Items[0].Title);
        Assert.Equal("Product", dto.Items[0].Kind);
        Assert.Equal("/img/4.png", dto.Items[0].ThumbnailUrl);
        Assert.Equal(1, dto.Items[0].Quantity);
        Assert.Equal(150_000m, dto.Items[0].UnitPrice);
        Assert.Equal(150_000m, dto.Items[0].TotalPrice);
        Assert.Null(dto.Items[0].StartTime);

        var slot = dto.Items[2];
        Assert.Equal("Slot", slot.Kind);
        Assert.Equal("Court 1", slot.Title);
        Assert.Equal("Club", slot.ClubName);
        Assert.Equal(slotStart, slot.StartTime);
        Assert.Equal(slotStart.AddHours(1), slot.EndTime);
        Assert.Equal(1, slot.Quantity);
        Assert.Equal(1_000_000m, slot.UnitPrice);
        Assert.Equal(1_000_000m, slot.TotalPrice);

        var balls = dto.Items[3];
        Assert.Equal("توپ دو", balls.Title);
        Assert.Equal(2, balls.Quantity);
        Assert.Equal(600_000m, balls.TotalPrice);
        Assert.DoesNotContain(dto.Items, i => i.Title == "راکت یک");

        var resultB = await WithUser(new CartController(db, service, new IdempotencyService(db)),
            db.PlayerProfiles.Find(seed.PlayerBProfileId)!.UserId).HeaderPreview(CancellationToken.None);
        var dtoB = Assert.IsType<CartHeaderPreviewDto>(Assert.IsType<OkObjectResult>(resultB.Result).Value);
        Assert.Equal(1, dtoB.ItemCount);
        Assert.Equal(9_999_999m, dtoB.SubtotalAmount);
        Assert.Single(dtoB.Items);
    }

    [Fact]
    public async Task Cart_header_preview_returns_empty_payload_when_no_active_cart()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var userAId = db.PlayerProfiles.Find(seed.PlayerAProfileId)!.UserId;

        var service = new CartService(db, new SlotService(db), fixture.Bookings(db), Clock);
        var controller = WithUser(new CartController(db, service, new IdempotencyService(db)), userAId);
        var result = await controller.HeaderPreview(CancellationToken.None);
        var dto = Assert.IsType<CartHeaderPreviewDto>(Assert.IsType<OkObjectResult>(result.Result).Value);

        Assert.Equal(0, dto.ItemCount);
        Assert.Equal(0m, dto.SubtotalAmount);
        Assert.Empty(dto.Items);
    }

    [Fact]
    public async Task Profile_summary_returns_header_fields_and_counts()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var profileA = db.PlayerProfiles.Find(seed.PlayerAProfileId)!;
        var profileB = db.PlayerProfiles.Find(seed.PlayerBProfileId)!;
        var userAId = profileA.UserId;

        profileA.Username = "ali_padel";
        profileA.IsPrivate = true;
        profileA.AvatarUrl = "/uploads/avatars/a.png";
        profileA.AvatarUpdatedAt = new DateTimeOffset(Now);

        var userC = Seed.User(db, "09120000013", db.Cities.First(), db.Provinces.First());
        var profileC = new PlayerProfile { UserId = userC.Id, Status = PlayerStatusEnum.Offline };
        db.PlayerProfiles.Add(profileC);
        await db.SaveChangesAsync();

        var slotA = new CourtTimeSlot { CourtId = seed.CourtId, StartTime = Now.AddHours(1), EndTime = Now.AddHours(2), Status = CourtSlotStatus.Available };
        var slotB = new CourtTimeSlot { CourtId = seed.CourtId, StartTime = Now.AddHours(3), EndTime = Now.AddHours(4), Status = CourtSlotStatus.Available };
        db.CourtTimeSlots.AddRange(slotA, slotB);
        await db.SaveChangesAsync();
        db.CourtBookings.AddRange(
            new CourtBooking { CourtTimeSlotId = slotA.Id, BookerPlayerProfileId = profileA.Id, TotalPrice = 1_000_000m, MinimumRequiredPayment = 500_000m, PaymentMode = BookingPaymentMode.FullPayment, Status = CourtBookingStatus.Confirmed, CreatedAt = Now },
            new CourtBooking { CourtTimeSlotId = slotB.Id, BookerPlayerProfileId = profileB.Id, TotalPrice = 1_000_000m, MinimumRequiredPayment = 500_000m, PaymentMode = BookingPaymentMode.FullPayment, Status = CourtBookingStatus.Confirmed, CreatedAt = Now });

        var tournament = new Tournament
        {
            ClubId = seed.ClubId, Title = "جام تست", Format = TournamentFormat.SingleElimination,
            Status = TournamentStatus.RegistrationOpen, StartDate = Now.Date.AddDays(2), EndDate = Now.Date.AddDays(3),
            RegistrationDeadline = Now.Date.AddDays(1), CreatedAt = Now
        };
        db.Tournaments.Add(tournament);
        await db.SaveChangesAsync();
        db.TournamentTeams.Add(new TournamentTeam
        {
            TournamentId = tournament.Id, Player1ProfileId = profileA.Id, Player2ProfileId = profileB.Id,
            Status = TournamentTeamStatus.Registered, CreatedAt = Now
        });

        db.PlayerFriendships.AddRange(
            new PlayerFriendship { Player1ProfileId = profileA.Id, Player2ProfileId = profileB.Id, RequestedByPlayerProfileId = profileA.Id, Status = FriendshipStatus.Accepted },
            new PlayerFriendship { Player1ProfileId = profileA.Id, Player2ProfileId = profileC.Id, RequestedByPlayerProfileId = profileC.Id, Status = FriendshipStatus.Pending });
        await db.SaveChangesAsync();

        var hub = new ProfileHubService(db, new SportPreferenceService(db), NullLogger<ProfileHubService>.Instance);
        var controller = WithUser(new ProfileHubController(db, hub, new SportPreferenceService(db)), userAId);
        var result = await controller.Summary(CancellationToken.None);
        var dto = OkValue(result);

        Assert.Equal(profileA.Id, dto.ProfileId);
        Assert.Equal(userAId, dto.UserId);
        Assert.Equal("Test 09120000011", dto.DisplayName);
        Assert.Equal("ali_padel", dto.Username);
        Assert.Equal("Tehran", dto.City);
        Assert.Equal(AvatarUrls.Versioned("/uploads/avatars/a.png", new DateTimeOffset(Now)), dto.AvatarUrl);
        Assert.True(dto.IsPrivate);
        Assert.Equal(1, dto.BookingsCount);
        Assert.Equal(1, dto.ActivitiesCount);
        Assert.Equal(1, dto.FriendsCount);

        Assert.Null(await hub.HeaderSummaryAsync(profileB.UserId, profileA.Id, CancellationToken.None));
    }
}
