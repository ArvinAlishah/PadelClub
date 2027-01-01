using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Controllers;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

public sealed class FixedTimeProvider : TimeProvider
{
    private readonly DateTimeOffset _now;
    public FixedTimeProvider(DateTimeOffset now) => _now = now;
    public override DateTimeOffset GetUtcNow() => _now;
}

public class Phase2ControllersTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly FixedTimeProvider Clock = new(Now);

    private static T WithUser<T>(T controller, int userId, params string[] roles) where T : ControllerBase
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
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

    private static T Anon<T>(T controller) where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity()),
                TraceIdentifier = "test-trace"
            }
        };
        return controller;
    }

    private static User NewUser(TestAppDbContext db, string mobile, string name = "User")
    {
        var city = db.Cities.FirstOrDefault();
        if (city is null)
        {
            var province = new Province { Name = "Tehran" };
            db.Add(province);
            db.SaveChanges();
            city = new City { Name = "Tehran", ProvinceId = province.Id };
            db.Add(city);
            db.SaveChanges();
        }
        var user = new User
        {
            Mobile = mobile,
            Name = name,
            LastName = "Test",
            PasswordHash = "x",
            CityId = city.Id,
            ProvinceId = city.ProvinceId
        };
        db.Add(user);
        db.SaveChanges();
        return user;
    }

    [Fact]
    public async Task Home_slides_public_filters_and_admin_crud()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        db.HomeSlides.AddRange(
            new HomeSlide { Title = "Second", ImageUrl = "/img/2.jpg", DisplayOrder = 2, IsActive = true, CreatedAt = Now.UtcDateTime },
            new HomeSlide { Title = "First", ImageUrl = "/img/1.jpg", DisplayOrder = 1, IsActive = true, CreatedAt = Now.UtcDateTime },
            new HomeSlide { Title = "Future", ImageUrl = "/img/f.jpg", DisplayOrder = 0, IsActive = true, StartsAt = Now.UtcDateTime.AddDays(1), CreatedAt = Now.UtcDateTime },
            new HomeSlide { Title = "Expired", ImageUrl = "/img/e.jpg", DisplayOrder = 0, IsActive = true, EndsAt = Now.UtcDateTime.AddDays(-1), CreatedAt = Now.UtcDateTime },
            new HomeSlide { Title = "Inactive", ImageUrl = "/img/i.jpg", DisplayOrder = 0, IsActive = false, CreatedAt = Now.UtcDateTime });
        await db.SaveChangesAsync();

        var publicController = Anon(new HomeSlidesController(db, Clock));
        var slides = (await publicController.List(CancellationToken.None)).Value;
        Assert.NotNull(slides);
        Assert.Equal(new[] { "First", "Second" }, slides!.Select(s => s.Title).ToArray());

        var adminId = NewUser(db, "09121110001").Id;
        var admin = WithUser(new AdminHomeSlidesController(db, Clock), adminId, AppRoles.Admin);

        var bad = await admin.Create(new HomeSlideUpsertDto { Title = "No image", ImageUrl = "   " }, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(bad.Result).StatusCode);

        var created = await admin.Create(new HomeSlideUpsertDto
        {
            Title = "New", ImageUrl = "/img/new.jpg", DisplayOrder = 3, LinkUrl = "/clubs"
        }, CancellationToken.None);
        var createdDto = Assert.IsType<AdminHomeSlideDto>(Assert.IsType<CreatedAtActionResult>(created.Result).Value);
        Assert.True(createdDto.IsActive);

        var updated = await admin.Update(createdDto.Id, new HomeSlideUpsertDto
        {
            Title = "Updated", ImageUrl = "/img/new.jpg", DisplayOrder = 5, IsActive = false
        }, CancellationToken.None);
        Assert.Equal("Updated", updated.Value!.Title);
        Assert.False(updated.Value!.IsActive);

        var deleted = await admin.Delete(createdDto.Id, CancellationToken.None);
        Assert.IsType<NoContentResult>(deleted);
        await using (var check = fixture.Create())
            Assert.False(await check.HomeSlides.AnyAsync(s => s.Id == createdDto.Id));
    }

    [Fact]
    public async Task Notifications_list_unread_read_and_preferences()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var user1 = NewUser(db, "09121110011");
        var user2 = NewUser(db, "09121110012");
        db.Notifications.AddRange(
            new Notification { UserId = user1.Id, Type = NotificationType.BookingConfirmed, Title = "A", Body = "a", CreatedAt = Now.UtcDateTime.AddMinutes(-1) },
            new Notification { UserId = user1.Id, Type = NotificationType.Refund, Title = "B", Body = "b", IsRead = true, ReadAt = Now.UtcDateTime, CreatedAt = Now.UtcDateTime.AddMinutes(-2) },
            new Notification { UserId = user2.Id, Type = NotificationType.System, Title = "C", Body = "c", CreatedAt = Now.UtcDateTime });
        await db.SaveChangesAsync();
        var otherNotificationId = await db.Notifications.Where(n => n.UserId == user2.Id).Select(n => n.Id).SingleAsync();

        var controller = WithUser(new NotificationsController(db, Clock), user1.Id);
        var page = (await controller.List(1, 20, false, CancellationToken.None)).Value!;
        Assert.Equal(2, page.Total);
        Assert.Equal("A", page.Items[0].Title);
        var unread = (await controller.List(1, 20, true, CancellationToken.None)).Value!;
        Assert.Equal(1, unread.Total);
        Assert.Equal(1, (await controller.UnreadCount(CancellationToken.None)).Value!.Count);

        Assert.Equal(404, Assert.IsType<ObjectResult>(await controller.MarkRead(otherNotificationId, CancellationToken.None)).StatusCode);

        var unreadId = page.Items[0].Id;
        Assert.IsType<NoContentResult>(await controller.MarkRead(unreadId, CancellationToken.None));
        Assert.Equal(0, (await controller.UnreadCount(CancellationToken.None)).Value!.Count);

        var prefs = (await controller.GetPreferences(CancellationToken.None)).Value!;
        Assert.True(prefs.PushEnabled);
        Assert.Null(prefs.QuietHoursStart);

        var badHours = await controller.UpdatePreferences(new UpdateNotificationPreferencesDto { QuietHoursStart = "23:00" }, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(badHours.Result).StatusCode);

        var saved = (await controller.UpdatePreferences(new UpdateNotificationPreferencesDto
        {
            PushEnabled = false, EmailEnabled = true, QuietHoursStart = "23:00", QuietHoursEnd = "07:00"
        }, CancellationToken.None)).Value!;
        Assert.False(saved.PushEnabled);
        Assert.Equal("23:00", saved.QuietHoursStart);
        Assert.Equal("07:00", (await controller.GetPreferences(CancellationToken.None)).Value!.QuietHoursEnd);

        db.Notifications.Add(new Notification { UserId = user1.Id, Type = NotificationType.System, Title = "D", Body = "d", CreatedAt = Now.UtcDateTime });
        await db.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await controller.MarkAllRead(CancellationToken.None));
        Assert.Equal(0, (await controller.UnreadCount(CancellationToken.None)).Value!.Count);
    }

    [Fact]
    public async Task Feedback_create_me_and_admin_resolve_notifies_user()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var user = NewUser(db, "09121110021", "Sara");
        var adminUser = NewUser(db, "09121110022", "Admin");

        var controller = WithUser(new FeedbackController(db, Clock), user.Id);
        var bad = await controller.Create(new CreateFeedbackDto { Type = 9, Subject = "s", Message = "m" }, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(bad).StatusCode);

        var created = await controller.Create(new CreateFeedbackDto
        {
            Type = (int)FeedbackType.BugReport, Subject = " مشکلی ", Message = " متن "
        }, CancellationToken.None);
        Assert.IsType<OkObjectResult>(created);

        var mine = (await controller.Mine(CancellationToken.None)).Value!;
        Assert.Single(mine);
        Assert.Equal("مشکلی", mine[0].Subject);
        Assert.Equal((int)FeedbackStatus.Pending, mine[0].Status);

        var admin = WithUser(new AdminFeedbackController(db, Clock), adminUser.Id, AppRoles.Admin);
        var resolved = await admin.Resolve(mine[0].Id, new ResolveFeedbackDto
        {
            Status = (int)FeedbackStatus.Resolved, Response = "برطرف شد"
        }, CancellationToken.None);
        Assert.Equal("برطرف شد", resolved.Value!.AdminResponse);
        Assert.NotNull(resolved.Value!.ResolvedAt);

        await using (var check = fixture.Create())
        {
            var feedback = await check.Feedbacks.SingleAsync();
            Assert.Equal((int)FeedbackStatus.Resolved, (int)feedback.Status);
            Assert.Equal(adminUser.Id, feedback.ResolvedByUserId);
            var notification = await check.Notifications.SingleAsync(n => n.UserId == user.Id);
            Assert.Equal(NotificationType.Feedback, notification.Type);
            Assert.Equal("برطرف شد", notification.Body);
        }

        var page = (await admin.List(status: (int)FeedbackStatus.Resolved, type: null, 1, 20, CancellationToken.None)).Value!;
        Assert.Equal(1, page.Total);
        var empty = (await admin.List(status: (int)FeedbackStatus.Pending, type: null, 1, 20, CancellationToken.None)).Value!;
        Assert.Equal(0, empty.Total);
    }

    [Fact]
    public async Task Club_extras_crud_soft_delete_and_owner_guard()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var ownerId = await db.Clubs.Where(c => c.Id == seed.ClubId)
            .Select(c => c.RentalOwnerProfile.UserId).SingleAsync();
        var strangerId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerAProfileId)
            .Select(p => p.UserId).SingleAsync();

        var stranger = WithUser(new ClubExtrasController(db), strangerId, AppRoles.Player);
        Assert.Equal(403, Assert.IsType<ObjectResult>((await stranger.List(seed.ClubId, true, CancellationToken.None)).Result).StatusCode);

        var controller = WithUser(new ClubExtrasController(db), ownerId, AppRoles.ClubOwner);
        var invalid = await controller.Create(seed.ClubId, new ExtraUpsertDto { Name = " ", PricingType = 1, Price = 10 }, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(invalid.Result).StatusCode);

        var created = await controller.Create(seed.ClubId, new ExtraUpsertDto
        {
            Name = "Racket", Description = "Pro", PricingType = (int)ExtraPricingType.Fixed, Price = 50000
        }, CancellationToken.None);
        var dto = Assert.IsType<ExtraDto>(Assert.IsType<CreatedAtActionResult>(created.Result).Value);

        var updated = await controller.Update(seed.ClubId, dto.Id, new ExtraUpsertDto
        {
            Name = "Racket 2", PricingType = (int)ExtraPricingType.PerPerson, Price = 60000
        }, CancellationToken.None);
        Assert.Equal("Racket 2", updated.Value!.Name);
        Assert.Equal((int)ExtraPricingType.PerPerson, updated.Value!.PricingType);

        Assert.IsType<NoContentResult>(await controller.Delete(seed.ClubId, dto.Id, CancellationToken.None));
        Assert.Empty((await controller.List(seed.ClubId, false, CancellationToken.None)).Value!);
        var all = (await controller.List(seed.ClubId, true, CancellationToken.None)).Value!;
        Assert.Single(all);
        Assert.False(all[0].IsActive);
        Assert.Equal(409, Assert.IsType<ObjectResult>((await controller.Update(seed.ClubId, dto.Id,
            new ExtraUpsertDto { Name = "X", PricingType = 1, Price = 1 }, CancellationToken.None)).Result).StatusCode);
    }

    [Fact]
    public async Task Coaches_enroll_review_slots_public_and_me()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var playerAUserId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerAProfileId).Select(p => p.UserId).SingleAsync();
        var playerBUserId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerBProfileId).Select(p => p.UserId).SingleAsync();

        var coachUser = NewUser(db, "09121110031", "Coach");
        var coach = new Coach
        {
            UserId = coachUser.Id, ExperienceYears = 5, Specialization = "Padel", HourlyRate = 200000,
            IsVerified = true, IsActive = true
        };
        db.Coaches.Add(coach);
        db.SaveChanges();

        var publicList = await Anon(new CoachesController(db, Clock)).List(null, 1, 12, CancellationToken.None);
        Assert.Equal(1, publicList.Value!.Total);
        Assert.Equal("Coach Test", publicList.Value!.Items[0].Name);

        var player = WithUser(new CoachesController(db, Clock), playerAUserId);
        Assert.IsType<NoContentResult>(await player.Enroll(coach.Id, CancellationToken.None));
        var detail = (await Anon(new CoachesController(db, Clock)).Get(coach.Id, CancellationToken.None)).Value!;
        Assert.False(detail.IsStudent);
        var studentDetail = (await player.Get(coach.Id, CancellationToken.None)).Value!;
        Assert.True(studentDetail.IsStudent);

        var earlyReview = await player.AddReview(coach.Id, new CoachReviewCreateDto { Rating = 5, Comment = "زودهنگام" }, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(earlyReview.Result).StatusCode);

        db.CoachAvailabilities.Add(new CoachAvailability
        {
            CoachId = coach.Id,
            StartAt = Now.UtcDateTime.AddHours(-2),
            EndAt = Now.UtcDateTime.AddHours(-1),
            Status = CoachSlotStatus.Reserved,
            ReservedByPlayerProfileId = seed.PlayerAProfileId
        });
        await db.SaveChangesAsync();

        var review = await player.AddReview(coach.Id, new CoachReviewCreateDto { Rating = 5, Comment = "عالی" }, CancellationToken.None);
        Assert.Equal(5, review.Value!.Rating);
        await using (var check = fixture.Create())
            Assert.Equal(5, (await check.Coaches.SingleAsync(c => c.Id == coach.Id)).AverageRating);

        var stranger = WithUser(new CoachesController(db, Clock), playerBUserId);
        var forbiddenReview = await stranger.AddReview(coach.Id, new CoachReviewCreateDto { Rating = 4 }, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(forbiddenReview.Result).StatusCode);

        var coachCtrl = WithUser(new CoachesController(db, Clock), coachUser.Id);
        var slotStart = Now.UtcDateTime.AddDays(1);
        var added = await coachCtrl.AddSlot(new CoachSlotUpsertDto { StartAt = slotStart, EndAt = slotStart.AddHours(1) }, CancellationToken.None);
        var slot = added.Value!;
        var overlap = await coachCtrl.AddSlot(new CoachSlotUpsertDto { StartAt = slotStart.AddMinutes(30), EndAt = slotStart.AddMinutes(90) }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(overlap.Result).StatusCode);
        var past = await coachCtrl.AddSlot(new CoachSlotUpsertDto { StartAt = Now.UtcDateTime.AddHours(-2), EndAt = Now.UtcDateTime.AddHours(-1) }, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(past.Result).StatusCode);

        var reserved = await player.ReserveSlot(coach.Id, slot.Id, CancellationToken.None);
        Assert.Equal(slot.Id, reserved.Value!.Id);
        Assert.Equal(409, Assert.IsType<ObjectResult>(await coachCtrl.DeleteSlot(slot.Id, CancellationToken.None)).StatusCode);

        var secondStart = Now.UtcDateTime.AddDays(2);
        var second = (await coachCtrl.AddSlot(new CoachSlotUpsertDto { StartAt = secondStart, EndAt = secondStart.AddHours(1) }, CancellationToken.None)).Value!;
        Assert.IsType<NoContentResult>(await coachCtrl.DeleteSlot(second.Id, CancellationToken.None));

        var me = (await coachCtrl.Me(CancellationToken.None)).Value!;
        Assert.True(me.IsVerified);
        Assert.Equal(1, me.TotalStudents);
        var students = (await coachCtrl.MyStudents(CancellationToken.None)).Value!;
        Assert.Single(students);
        Assert.Equal(seed.PlayerAProfileId, students[0].PlayerProfileId);

        Assert.IsType<NoContentResult>(await player.Unenroll(coach.Id, CancellationToken.None));
        await using (var check = fixture.Create())
            Assert.Equal(0, (await check.Coaches.SingleAsync(c => c.Id == coach.Id)).TotalStudents);
    }

    [Fact]
    public async Task Admin_console_dashboard_clubs_courts_coaches_matches_and_audit()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var adminUser = NewUser(db, "09121110041", "Admin");

        var dashboard = (await WithUser(new AdminDashboardController(db, Clock), adminUser.Id, AppRoles.Admin)
            .Get(CancellationToken.None)).Value!;
        Assert.Equal(1, dashboard.ClubsApproved);
        Assert.Equal(0, dashboard.BookingsToday);

        var clubsCtrl = WithUser(new AdminClubsController(db), adminUser.Id, AppRoles.Admin);
        var clubs = (await clubsCtrl.List((int)ClubStatus.Approved, null, 1, 20, CancellationToken.None)).Value!;
        Assert.Equal(1, clubs.Total);
        Assert.Equal(1, clubs.Items[0].CourtsCount);
        var courts = (await clubsCtrl.Courts(seed.ClubId, CancellationToken.None)).Value!;
        Assert.Single(courts);

        var courtsCtrl = WithUser(new AdminCourtsController(db, Clock), adminUser.Id, AppRoles.Admin);
        Assert.Equal(400, Assert.IsType<ObjectResult>(await courtsCtrl.Deactivate(seed.CourtId, new ReasonDto(), CancellationToken.None)).StatusCode);
        Assert.IsType<NoContentResult>(await courtsCtrl.Deactivate(seed.CourtId, new ReasonDto { Reason = "تعمیر" }, CancellationToken.None));
        Assert.Equal(409, Assert.IsType<ObjectResult>(await courtsCtrl.Deactivate(seed.CourtId, new ReasonDto { Reason = "تعمیر" }, CancellationToken.None)).StatusCode);

        var coachUser = NewUser(db, "09121110042", "NewCoach");
        var pendingCoach = new Coach { UserId = coachUser.Id, ExperienceYears = 1, Specialization = "Tennis", IsVerified = false, IsActive = true };
        db.Coaches.Add(pendingCoach);
        await db.SaveChangesAsync();

        var coachesCtrl = WithUser(new AdminCoachesController(db, Clock), adminUser.Id, AppRoles.Admin);
        var pending = (await coachesCtrl.List(false, null, null, 1, 20, CancellationToken.None)).Value!;
        Assert.Equal(1, pending.Total);
        Assert.IsType<NoContentResult>(await coachesCtrl.Verify(pendingCoach.Id, new ReasonDto { Reason = "مدارک بررسی شد" }, CancellationToken.None));
        Assert.Equal(409, Assert.IsType<ObjectResult>(await coachesCtrl.Verify(pendingCoach.Id, new ReasonDto { Reason = "دوباره" }, CancellationToken.None)).StatusCode);

        var match = new Match
        {
            CreatorPlayerProfileId = seed.PlayerAProfileId, Title = "Admin match", RequiredPlayersCount = 4,
            Status = MatchStatus.Recruiting, IsActive = true, PreferredStartAt = Now.UtcDateTime.AddDays(1)
        };
        db.Matches.Add(match);
        await db.SaveChangesAsync();

        var matchesCtrl = WithUser(new AdminMatchesController(db, Clock), adminUser.Id, AppRoles.Admin);
        var matchList = (await matchesCtrl.List(null, true, null, 1, 20, CancellationToken.None)).Value!;
        Assert.Equal(1, matchList.Total);
        Assert.Equal("Admin match", matchList.Items[0].Title);
        var matchDetail = (await matchesCtrl.Get(match.Id, CancellationToken.None)).Value!;
        Assert.False(matchDetail.ResultVoided);
        Assert.IsType<NoContentResult>(await matchesCtrl.Deactivate(match.Id, new ReasonDto { Reason = "گزارش تخلف" }, CancellationToken.None));
        Assert.Equal(409, Assert.IsType<ObjectResult>(await matchesCtrl.Deactivate(match.Id, new ReasonDto { Reason = "تکراری" }, CancellationToken.None)).StatusCode);

        var auditCtrl = WithUser(new AdminAuditController(db), adminUser.Id, AppRoles.Admin);
        var courtAudit = (await auditCtrl.List("court.deactivate", "Court", 1, 20, CancellationToken.None)).Value!;
        Assert.Equal(1, courtAudit.Total);
        Assert.Equal("Admin Test", courtAudit.Items[0].UserName);
        var coachAudit = (await auditCtrl.List("coach.verify", null, 1, 20, CancellationToken.None)).Value!;
        Assert.Equal(1, coachAudit.Total);
        var matchAudit = (await auditCtrl.List("match.deactivate", null, 1, 20, CancellationToken.None)).Value!;
        Assert.Equal(1, matchAudit.Total);
    }

    [Fact]
    public async Task Admin_booking_cancel_refunds_and_audits()
    {
        using var fixture = new TestDb();
        int bookingId, playerProfileId, playerUserId, adminUserId;

        await using (var db = fixture.Create())
        {
            var localDate = DateTime.UtcNow.AddDays(7).Date;
            var seed = Seed.Club(db, localDate);
            playerProfileId = seed.PlayerAProfileId;
            adminUserId = NewUser(db, "09121110051", "Admin").Id;
            playerUserId = await db.PlayerProfiles.Where(p => p.Id == playerProfileId).Select(p => p.UserId).SingleAsync();

            var create = await fixture.Bookings(db).CreateAsync(playerProfileId, new BookingCreateDto
            {
                CourtId = seed.CourtId,
                StartTime = Seed.SlotStartUtc(localDate, 18),
                PaymentMode = BookingPaymentMode.FullPayment
            }, CancellationToken.None);
            Assert.True(create.Ok, $"unexpected failure: {create.Status} {create.Code}");
            bookingId = create.Value!;

            var wallet = new Wallet { UserId = playerUserId, Balance = 0m, RowVersion = new byte[8], CreatedAt = DateTime.UtcNow };
            db.Wallets.Add(wallet);
            await db.SaveChangesAsync();
            new WalletService(db).Credit(wallet, 1_000_000m, LedgerEntryType.TopUp, "Test", null, "test:admin-cancel:wallet", "seed");
            await db.SaveChangesAsync();
        }

        await using (var payDb = fixture.Create())
        {
            var pay = await fixture.Bookings(payDb).PayAsync(playerUserId, playerProfileId, bookingId,
                new PayDto { Method = PaymentMethod.Wallet, Amount = 1_000_000m }, CancellationToken.None);
            Assert.True(pay.Ok, $"unexpected failure: {pay.Status} {pay.Code}");
        }
        await using (var check = fixture.Create())
            Assert.Equal(CourtBookingStatus.Confirmed, (await check.CourtBookings.SingleAsync(b => b.Id == bookingId)).Status);

        await using (var adminDb = fixture.Create())
        {
            var controller = WithUser(new AdminBookingsController(adminDb, fixture.Bookings(adminDb), Clock), adminUserId, AppRoles.Admin);

            var noReason = await controller.Cancel(bookingId, new ReasonDto(), CancellationToken.None);
            Assert.Equal(400, Assert.IsType<ObjectResult>(noReason).StatusCode);

            var missing = await controller.Cancel(999999, new ReasonDto { Reason = "test" }, CancellationToken.None);
            Assert.Equal(404, Assert.IsType<ObjectResult>(missing).StatusCode);

            var cancelled = await controller.Cancel(bookingId, new ReasonDto { Reason = "تخلف رزرو" }, CancellationToken.None);
            var ok = Assert.IsType<OkObjectResult>(cancelled);
            Assert.Equal(1_000_000m, ok.Value!.GetType().GetProperty("refunded")!.GetValue(ok.Value));

            var again = await controller.Cancel(bookingId, new ReasonDto { Reason = "تکرار" }, CancellationToken.None);
            Assert.Equal(409, Assert.IsType<ObjectResult>(again).StatusCode);
        }

        await using (var verify = fixture.Create())
        {
            var booking = await verify.CourtBookings.Include(b => b.CourtTimeSlot).SingleAsync(b => b.Id == bookingId);
            Assert.Equal(CourtBookingStatus.CancelledByAdmin, booking.Status);
            Assert.Equal(CourtSlotStatus.Available, booking.CourtTimeSlot.Status);
            Assert.Equal(1_000_000m, (await verify.Wallets.SingleAsync(w => w.UserId == playerUserId)).Balance);

            var audit = await verify.AuditLogs.SingleAsync(a => a.Action == "booking.cancel" && a.EntityId == bookingId.ToString());
            Assert.Equal("CourtBooking", audit.EntityType);
            Assert.Equal(adminUserId, audit.UserId);
            using var body = JsonDocument.Parse(audit.NewValuesJson!);
            Assert.Equal("تخلف رزرو", body.RootElement.GetProperty("reason").GetString());
            Assert.Equal(1_000_000m, body.RootElement.GetProperty("refunded").GetDecimal());
        }
    }

    [Fact]
    public async Task Admin_match_result_void_and_restore()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var adminUser = NewUser(db, "09121110052", "Admin");

        var match = new Match
        {
            CreatorPlayerProfileId = seed.PlayerAProfileId, Title = "Result match", RequiredPlayersCount = 4,
            Status = MatchStatus.Completed, IsActive = true, PreferredStartAt = Now.UtcDateTime.AddDays(-1)
        };
        db.Matches.Add(match);
        await db.SaveChangesAsync();

        var result = new MatchResult { MatchId = match.Id, WinnerTeam = 1, RecordedAt = Now.UtcDateTime };
        db.MatchResults.Add(result);
        await db.SaveChangesAsync();

        var controller = WithUser(new AdminMatchesController(db, Clock), adminUser.Id, AppRoles.Admin);
        var voidDto = new AdminMatchesController.VoidResultDto("نتیجه اشتباه");

        var noReason = await controller.Void(match.Id, new AdminMatchesController.VoidResultDto(null), CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(noReason).StatusCode);

        var missing = await controller.Void(999999, voidDto, CancellationToken.None);
        Assert.Equal(404, Assert.IsType<ObjectResult>(missing).StatusCode);

        Assert.IsType<NoContentResult>(await controller.Void(match.Id, voidDto, CancellationToken.None));
        await using (var verify = fixture.Create())
        {
            var row = await verify.MatchResults.SingleAsync(r => r.Id == result.Id);
            Assert.True(row.IsVoided);
            Assert.Equal("نتیجه اشتباه", row.VoidReason);
            Assert.Equal(Now.UtcDateTime, row.VoidedAt);
            Assert.Equal(adminUser.Id, row.VoidedByUserId);
            var voidAudit = await verify.AuditLogs.SingleAsync(a => a.Action == "match.result.void" && a.EntityId == result.Id.ToString());
            Assert.Equal(adminUser.Id, voidAudit.UserId);
            using (var body = JsonDocument.Parse(voidAudit.NewValuesJson!))
                Assert.Equal("نتیجه اشتباه", body.RootElement.GetProperty("reason").GetString());
        }

        var alreadyVoided = await controller.Void(match.Id, new AdminMatchesController.VoidResultDto("تکرار"), CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(alreadyVoided).StatusCode);

        var restoreNoReason = await controller.Restore(match.Id, new ReasonDto(), CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(restoreNoReason).StatusCode);

        var restoreMissing = await controller.Restore(999999, new ReasonDto { Reason = "test" }, CancellationToken.None);
        Assert.Equal(404, Assert.IsType<ObjectResult>(restoreMissing).StatusCode);

        Assert.IsType<NoContentResult>(await controller.Restore(match.Id, new ReasonDto { Reason = "اعتراض پذیرفته شد" }, CancellationToken.None));
        await using (var verify = fixture.Create())
        {
            var row = await verify.MatchResults.SingleAsync(r => r.Id == result.Id);
            Assert.False(row.IsVoided);
            Assert.Null(row.VoidReason);
            Assert.Null(row.VoidedAt);
            Assert.Null(row.VoidedByUserId);
            var audit = await verify.AuditLogs.SingleAsync(a => a.Action == "match.result.restore" && a.EntityId == result.Id.ToString());
            Assert.Equal(adminUser.Id, audit.UserId);
            using var body = JsonDocument.Parse(audit.NewValuesJson!);
            Assert.Equal("اعتراض پذیرفته شد", body.RootElement.GetProperty("reason").GetString());
        }

        var notVoided = await controller.Restore(match.Id, new ReasonDto { Reason = "تکرار" }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(notVoided).StatusCode);
    }
}
