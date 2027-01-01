using System.Security.Claims;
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

public class SportsCourtsAdminTests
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

    private static Club NewApprovedClub(TestAppDbContext db, string mobile, int cityId, string name)
    {
        var user = NewUser(db, mobile, "Owner");
        var profile = new RentalOwnerProfile { UserId = user.Id, IsVerified = true, BusinessName = name };
        db.Add(profile);
        db.SaveChanges();
        var club = new Club
        {
            RentalOwnerProfileId = profile.Id,
            Name = name,
            Status = ClubStatus.Approved,
            IsActive = true,
            CityId = cityId,
            EstablishmentYear = 1400
        };
        db.Add(club);
        db.SaveChanges();
        return club;
    }

    private static async Task<CourtBooking> AddFutureBookingAsync(TestAppDbContext db, ClubFixture seed)
    {
        var slot = new CourtTimeSlot
        {
            CourtId = seed.CourtId,
            StartTime = Now.UtcDateTime.AddHours(2),
            EndTime = Now.UtcDateTime.AddHours(3),
            Status = CourtSlotStatus.Booked
        };
        db.CourtTimeSlots.Add(slot);
        await db.SaveChangesAsync();
        var booking = new CourtBooking
        {
            CourtTimeSlotId = slot.Id,
            BookerPlayerProfileId = seed.PlayerAProfileId,
            TotalPrice = 1_000_000m,
            MinimumRequiredPayment = 500_000m,
            PaymentMode = BookingPaymentMode.FullPayment,
            Status = CourtBookingStatus.Confirmed,
            CreatedAt = Now.UtcDateTime,
            HoldExpiresAt = Now.UtcDateTime.AddMinutes(15)
        };
        db.CourtBookings.Add(booking);
        await db.SaveChangesAsync();
        return booking;
    }

    private static T AssertCreated<T>(ActionResult<T> result)
    {
        object? value = result.Result switch
        {
            CreatedResult created => created.Value,
            CreatedAtActionResult createdAt => createdAt.Value,
            _ => throw new Xunit.Sdk.XunitException($"Expected Created result, got {result.Result?.GetType().Name}")
        };
        return Assert.IsType<T>(value);
    }

    [Fact]
    public async Task Public_sports_lists_active_sports_with_city_filtered_counts()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        Seed.Club(db, Now.UtcDateTime.Date);
        var province = new Province { Name = "Isfahan" };
        db.Add(province);
        db.SaveChanges();
        var city2 = new City { Name = "Isfahan", ProvinceId = province.Id };
        db.Add(city2);
        db.SaveChanges();
        var football = new Sport { Name = "فوتبال", Slug = "football", DisplayOrder = 2, IsActive = true };
        db.Add(football);
        db.SaveChanges();
        var club2 = NewApprovedClub(db, "09121230041", city2.Id, "Football Club");
        db.Courts.Add(new Court
        {
            ClubId = club2.Id, Name = "Pitch 1", SportId = football.Id, HourlyRate = 900_000m,
            MinimumBookingPayment = 400_000m, IsActive = true
        });
        await db.SaveChangesAsync();

        var controller = new SportsController(db);
        var all = await controller.List(null, CancellationToken.None);
        Assert.Equal(new[] { "پدل", "فوتبال" }, all.Select(s => s.Name).ToArray());
        Assert.Equal(1, all.Single(s => s.Slug == "padel").CourtsCount);
        Assert.Equal(1, all.Single(s => s.Slug == "football").CourtsCount);

        var inCity2 = await controller.List(city2.Id, CancellationToken.None);
        Assert.Equal(0, inCity2.Single(s => s.Slug == "padel").CourtsCount);
        Assert.Equal(1, inCity2.Single(s => s.Slug == "football").CourtsCount);
    }

    [Fact]
    public async Task Admin_sports_crud_requires_superadmin_and_validates()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        Seed.Club(db, Now.UtcDateTime.Date);
        var adminUser = NewUser(db, "09121230001", "Admin");
        var superUser = NewUser(db, "09121230002", "Super");

        var asAdmin = WithUser(new AdminSportsController(db, Clock), adminUser.Id, AppRoles.Admin);
        var denied = await asAdmin.Create(new SportUpsertDto { Name = "فوتبال", Slug = "football" }, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(denied.Result).StatusCode);

        var asSuper = WithUser(new AdminSportsController(db, Clock), superUser.Id, AppRoles.SuperAdmin);
        var badSlug = await asSuper.Create(new SportUpsertDto { Name = "فوتبال", Slug = "Bad Slug!" }, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(badSlug.Result).StatusCode);

        var dupName = await asSuper.Create(new SportUpsertDto { Name = "پدل", Slug = "new-slug" }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(dupName.Result).StatusCode);
        var dupSlug = await asSuper.Create(new SportUpsertDto { Name = "ورزش نو", Slug = "PADEL" }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(dupSlug.Result).StatusCode);

        var created = AssertCreated(await asSuper.Create(
            new SportUpsertDto { Name = "فوتبال", Slug = "football", DisplayOrder = 2, IsActive = true },
            CancellationToken.None));
        Assert.Equal("football", created.Slug);
        Assert.Equal(0, created.CourtsCount);

        var updated = await asSuper.Update(created.Id,
            new SportUpsertDto { Name = "فوتبال ساحلی", Slug = "beach-football", DisplayOrder = 3, IsActive = true },
            CancellationToken.None);
        Assert.IsType<NoContentResult>(updated);
        db.ChangeTracker.Clear();
        Assert.Equal("beach-football", (await db.Sports.FindAsync(created.Id))!.Slug);

        var deleteInUse = await asSuper.Delete(1, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(deleteInUse).StatusCode);
        Assert.IsType<NoContentResult>(await asSuper.Delete(created.Id, CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.False((await db.Sports.FindAsync(created.Id))!.IsActive);

        var deactivateInUse = await asSuper.Update(1,
            new SportUpsertDto { Name = "پدل", Slug = "padel", DisplayOrder = 1, IsActive = false }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(deactivateInUse).StatusCode);

        var court = await db.Courts.FirstAsync();
        court.IsActive = false;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var lastActive = await asSuper.Delete(1, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(lastActive).StatusCode);

        var audit = await db.AuditLogs.Where(a => a.Action.StartsWith("sport.")).ToListAsync();
        Assert.Contains(audit, a => a.Action == "sport.create");
        Assert.Contains(audit, a => a.Action == "sport.update");
        Assert.Contains(audit, a => a.Action == "sport.deactivate");
    }

    [Fact]
    public async Task Admin_courts_crud_validates_sport_duplicate_and_future_bookings()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var adminUser = NewUser(db, "09121230011", "Admin");

        var clubsCtrl = WithUser(new AdminClubsController(db, Clock), adminUser.Id, AppRoles.Admin);
        var courtsCtrl = WithUser(new AdminCourtsController(db, Clock), adminUser.Id, AppRoles.Admin);

        var badSport = await clubsCtrl.CreateCourt(seed.ClubId,
            new CourtUpsertDto { Name = "Court 2", SportId = 999, HourlyRate = 900_000m, MinimumBookingPayment = 400_000m },
            CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(badSport.Result).StatusCode);

        var created = AssertCreated(await clubsCtrl.CreateCourt(seed.ClubId,
            new CourtUpsertDto
            {
                Name = "Court 2", SportId = 1, IsIndoor = true, HourlyRate = 900_000m,
                MinimumBookingPayment = 400_000m, Features = new List<string> { "نور", "نور", "رختکن" }
            }, CancellationToken.None));
        Assert.True(created.IsIndoor);
        Assert.Equal("پدل", created.SportName);

        var duplicate = await clubsCtrl.CreateCourt(seed.ClubId,
            new CourtUpsertDto { Name = "court 2", SportId = 1, HourlyRate = 900_000m, MinimumBookingPayment = 400_000m },
            CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(duplicate.Result).StatusCode);

        var list = (await courtsCtrl.List(seed.ClubId, null, "Court 2", null, 1, 20, CancellationToken.None)).Value!;
        Assert.Equal(1, list.Total);
        Assert.Equal(created.Id, list.Items[0].Id);
        Assert.Equal(0, list.Items[0].UpcomingBookings);

        Assert.IsType<NoContentResult>(await courtsCtrl.Update(created.Id,
            new CourtUpsertDto
            {
                Name = "Court 3", SportId = 1, IsIndoor = false, HourlyRate = 950_000m,
                MinimumBookingPayment = 450_000m, Features = new List<string> { "نور" }
            }, CancellationToken.None));
        db.ChangeTracker.Clear();
        var updated = await db.Courts.Include(c => c.Images).FirstAsync(c => c.Id == created.Id);
        Assert.Equal("Court 3", updated.Name);
        Assert.Equal(950_000m, updated.HourlyRate);
        Assert.Equal(new[] { "نور" }, updated.Features.ToArray());

        Assert.IsType<NoContentResult>(await courtsCtrl.Deactivate(created.Id, new ReasonDto { Reason = "تعمیر" }, CancellationToken.None));
        Assert.Contains(await db.AuditLogs.Where(a => a.EntityType == "Court").ToListAsync(), a => a.Action == "court.deactivate");

        await AddFutureBookingAsync(db, seed);
        var blocked = await courtsCtrl.Deactivate(seed.CourtId, new ReasonDto { Reason = "تعمیر" }, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(blocked).StatusCode);

        var missing = await courtsCtrl.Deactivate(999_999, new ReasonDto { Reason = "تعمیر" }, CancellationToken.None);
        Assert.Equal(404, Assert.IsType<ObjectResult>(missing).StatusCode);
    }

    [Fact]
    public async Task Owner_court_form_requires_valid_sport_unique_name_and_saves_indoor()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var ownerUserId = db.Clubs.Where(c => c.Id == seed.ClubId)
            .Select(c => c.RentalOwnerProfile.UserId).First();
        var ownerCtrl = WithUser(new CourtsController(db), ownerUserId, AppRoles.ClubOwner);

        var badSport = await ownerCtrl.Create(seed.ClubId,
            new CourtUpsertDto { Name = "Court 2", SportId = 999, HourlyRate = 900_000m, MinimumBookingPayment = 400_000m },
            CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(badSport.Result).StatusCode);

        var created = AssertCreated(await ownerCtrl.Create(seed.ClubId,
            new CourtUpsertDto
            {
                Name = "Court 2", SportId = 1, IsIndoor = true, HourlyRate = 900_000m,
                MinimumBookingPayment = 400_000m
            }, CancellationToken.None));
        Assert.True(created.IsIndoor);
        Assert.Equal(1, created.SportId);
        Assert.Equal("پدل", created.SportName);

        var duplicate = await ownerCtrl.Create(seed.ClubId,
            new CourtUpsertDto { Name = "COURT 1", SportId = 1, HourlyRate = 900_000m, MinimumBookingPayment = 400_000m },
            CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(duplicate.Result).StatusCode);

        var defaultSport = AssertCreated(await ownerCtrl.Create(seed.ClubId,
            new CourtUpsertDto { Name = "Court 3", HourlyRate = 800_000m, MinimumBookingPayment = 300_000m },
            CancellationToken.None));
        Assert.Equal(1, defaultSport.SportId);

        var list = (await ownerCtrl.List(seed.ClubId, CancellationToken.None)).Value!;
        Assert.Equal(3, list.Count);
        Assert.All(list, c => Assert.Equal("پدل", c.SportName));

        var otherUser = NewUser(db, "09121230021", "Stranger");
        var stranger = WithUser(new CourtsController(db), otherUser.Id, AppRoles.ClubOwner);
        var forbidden = await stranger.Create(seed.ClubId,
            new CourtUpsertDto { Name = "Hack", SportId = 1, HourlyRate = 900_000m, MinimumBookingPayment = 400_000m },
            CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(forbidden.Result).StatusCode);
    }

    [Fact]
    public async Task Home_cards_and_club_search_filter_by_sport()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var province = new Province { Name = "Isfahan" };
        db.Add(province);
        db.SaveChanges();
        var city2 = new City { Name = "Isfahan", ProvinceId = province.Id };
        db.Add(city2);
        db.SaveChanges();
        var football = new Sport { Name = "فوتبال", Slug = "football", DisplayOrder = 2, IsActive = true };
        db.Add(football);
        db.SaveChanges();
        var club2 = NewApprovedClub(db, "09121230042", city2.Id, "Football Club");
        db.Courts.Add(new Court
        {
            ClubId = club2.Id, Name = "Pitch 1", SportId = football.Id, HourlyRate = 900_000m,
            MinimumBookingPayment = 400_000m, IsActive = true
        });
        await db.SaveChangesAsync();

        var cards = new CardQueryService(db, Clock);
        var footballCourts = await cards.CourtCardsAsync(cards.PublicCourts(null, football.Id), 10, CancellationToken.None);
        Assert.Single(footballCourts);
        Assert.Equal("Pitch 1", footballCourts[0].Name);
        Assert.Equal("فوتبال", footballCourts[0].SportName);

        var padelCourts = await cards.CourtCardsAsync(cards.PublicCourts(null, 1), 10, CancellationToken.None);
        Assert.Single(padelCourts);
        Assert.Equal(seed.CourtId, padelCourts[0].Id);

        var footballClubs = await cards.ClubCardsAsync(cards.PublicClubs(null, football.Id), 10, CancellationToken.None);
        Assert.Single(footballClubs);
        Assert.Equal("Football Club", footballClubs[0].Name);

        var clubsCtrl = new ClubsController(db);
        var searchFootball = (await clubsCtrl.Search(new ClubSearchQuery { SportId = football.Id }, CancellationToken.None)).Value!;
        Assert.Equal(1, searchFootball.Total);
        Assert.Equal("Football Club", searchFootball.Items[0].Name);

        var searchPadel = (await clubsCtrl.Search(new ClubSearchQuery { SportId = 1 }, CancellationToken.None)).Value!;
        Assert.Equal(1, searchPadel.Total);
        Assert.Equal("Club", searchPadel.Items[0].Name);
    }

    [Fact]
    public async Task Admin_product_create_rejects_invalid_club_and_city_delete_guards_active_clubs()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var adminUser = NewUser(db, "09121230031", "Admin");
        var cityId = db.Clubs.Where(c => c.Id == seed.ClubId).Select(c => c.CityId).First();

        var products = WithUser(new ProductsController(db), adminUser.Id, AppRoles.Admin);
        var badClub = await products.Create(new ProductUpsertDto
        {
            Name = "Racket", Category = ProductCategory.Racket, Price = 1_000_000m, StockQuantity = 3, ClubId = 999_999
        }, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(badClub.Result).StatusCode);

        var locations = WithUser(new LocationsController(db), adminUser.Id, AppRoles.Admin);
        var blocked = await locations.DeleteCity(cityId, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(blocked).StatusCode);
    }
}
