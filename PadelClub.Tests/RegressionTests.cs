using System.Data.Common;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using SkiaSharp;
using Swashbuckle.AspNetCore.Swagger;
using Swashbuckle.AspNetCore.SwaggerGen;
using PadelClub.Common;
using PadelClub.Controllers;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

public class RegressionTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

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

    private static string ErrorCode(IActionResult result)
        => (string)Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(result).Value).Extensions["code"]!;

    private static async Task<PlayerProfile> NewProfileAsync(TestAppDbContext db, string mobile)
    {
        var city = await db.Cities.FirstAsync();
        var user = new User
        {
            Mobile = mobile,
            Name = "Test",
            LastName = "Player",
            PasswordHash = "x",
            CityId = city.Id,
            ProvinceId = city.ProvinceId
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var profile = new PlayerProfile { UserId = user.Id, Status = PlayerStatusEnum.Online };
        db.PlayerProfiles.Add(profile);
        await db.SaveChangesAsync();
        return profile;
    }

    [Fact]
    public async Task Match_result_winner_comes_from_set_wins_and_delete_respects_edit_window()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var profileA = await db.PlayerProfiles.Include(p => p.User).SingleAsync(p => p.Id == seed.PlayerAProfileId);
        var profileB = await db.PlayerProfiles.SingleAsync(p => p.Id == seed.PlayerBProfileId);
        var profileC = await NewProfileAsync(db, "09120000001");
        var profileD = await NewProfileAsync(db, "09120000002");

        var match = new Match
        {
            CreatorPlayerProfileId = profileA.Id,
            Title = "Regression match",
            Status = MatchStatus.Completed,
            IsActive = true,
            PreferredStartAt = Now.UtcDateTime.AddDays(-1)
        };
        db.Matches.Add(match);
        await db.SaveChangesAsync();

        foreach (var profileId in new[] { profileA.Id, profileB.Id, profileC.Id, profileD.Id })
        {
            db.MatchParticipants.Add(new MatchParticipant
            {
                MatchId = match.Id,
                PlayerProfileId = profileId,
                Status = MatchParticipantStatus.Accepted,
                JoinSource = MatchJoinSource.Creator,
                JoinedAt = Now.UtcDateTime.AddDays(-2)
            });
        }
        await db.SaveChangesAsync();

        var controller = WithUser(new MatchResultsController(db), profileA.UserId);
        var dto = new MatchResultsController.SaveResultDto(
            new[] { profileA.Id, profileC.Id },
            new[] { profileB.Id, profileD.Id },
            // Team A wins two close sets but loses the middle set heavily: total points favor Team B,
            // yet Team A must be the winner because it won two sets.
            new List<MatchResultsController.ResultSetDto>
            {
                new(6, 4),
                new(0, 7),
                new(6, 4)
            });

        var saved = Assert.IsType<OkObjectResult>(await controller.Save(match.Id, dto, CancellationToken.None));
        var result = Assert.IsType<MatchResultsController.MatchResultDto>(saved.Value);
        Assert.Equal(1, result.WinnerTeam);
        Assert.Equal(2, result.Players.Count(p => p.IsWinner));

        await db.MatchResults.Where(r => r.MatchId == match.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RecordedAt, Now.UtcDateTime.AddHours(-72)));
        db.ChangeTracker.Clear();

        var delete = await controller.Delete(match.Id, CancellationToken.None);
        Assert.Equal(409, Assert.IsType<ObjectResult>(delete).StatusCode);
        Assert.Equal("EDIT_WINDOW_CLOSED", ErrorCode(delete));
    }

    [Fact]
    public async Task Order_pay_does_not_overwrite_an_existing_gateway_authority()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var userId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerAProfileId).Select(p => p.UserId).SingleAsync();

        var product = new Product
        {
            Name = "Racket",
            Category = ProductCategory.Racket,
            Price = 100000,
            StockQuantity = 5,
            IsActive = true,
            RowVersion = new byte[8]
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var order = new Order
        {
            UserId = userId,
            TotalAmount = product.Price,
            Status = OrderStatus.Pending,
            DeliveryAddress = "Test Address",
            Gateway = "fake",
            Authority = "AUTH-EXISTING",
            CreatedAt = Now.UtcDateTime,
            RowVersion = new byte[8]
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        var wallets = new WalletService(db);
        var payments = new PaymentService(new FakeGateway(), Options.Create(new PaymentOptions()));
        var controller = WithUser(new OrdersController(db, wallets, payments,
            new OrderService(db, wallets), new PaymentGatewayFactory(
                new[] { new FakeGateway() }, Options.Create(new PaymentOptions())),
            Options.Create(new PaymentOptions()), new IdempotencyService(db)), userId);

        var response = await controller.Pay(order.Id, new OrderPayDto { Method = PaymentMethod.Gateway }, CancellationToken.None, null);
        var error = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(409, error.StatusCode);

        await using var check = fixture.Create();
        var stored = await check.Orders.SingleAsync(o => o.Id == order.Id);
        Assert.Equal("AUTH-EXISTING", stored.Authority);
        Assert.Equal(OrderStatus.Pending, stored.Status);
    }

    [Fact]
    public async Task Expired_published_listing_is_hidden_from_public_but_visible_to_seller()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var sellerId = await db.Clubs.Where(c => c.Id == seed.ClubId)
            .Select(c => c.RentalOwnerProfile.UserId).SingleAsync();
        var cityId = await db.Cities.Select(c => c.Id).FirstAsync();

        var listing = new Listing
        {
            SellerUserId = sellerId,
            Type = ListingType.CourtForSale,
            Status = ListingStatus.Published,
            Title = "Expired listing",
            Price = 1000000,
            CityId = cityId,
            CreatedAt = Now.UtcDateTime.AddDays(-70),
            PublishedAt = Now.UtcDateTime.AddDays(-61),
            ExpiresAt = Now.UtcDateTime.AddDays(-1),
            IsActive = true
        };
        db.Listings.Add(listing);
        await db.SaveChangesAsync();

        var publicResult = await Anon(new ListingsController(db)).Get(listing.Id, CancellationToken.None);
        Assert.IsType<NotFoundResult>(publicResult.Result);

        var sellerResult = await WithUser(new ListingsController(db), sellerId).Get(listing.Id, CancellationToken.None);
        Assert.NotNull(sellerResult.Value);
    }

    [Fact]
    public async Task Transaction_app_lock_is_noop_on_sqlite()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var acquired = await DatabaseAppLock.TryAcquireTransactionAsync(db, "padelclub:orders", CancellationToken.None);

        Assert.True(acquired);
    }

    [Fact]
    public async Task Transaction_app_lock_executes_sp_getapplock_inside_the_current_transaction_on_sql_server()
    {
        var connection = new FakeDbConnection { ScalarResult = 0 };
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options;
        await using var db = new AppDbContext(options);
        await using var tx = await db.Database.BeginTransactionAsync();

        var acquired = await DatabaseAppLock.TryAcquireTransactionAsync(db, "padelclub:orders", CancellationToken.None);

        Assert.True(acquired);
        var command = Assert.Single(connection.Commands);
        Assert.Contains("sp_getapplock", command.CommandText);
        Assert.Same(tx.GetDbTransaction(), command.Transaction);
        Assert.Equal(1, command.ExecuteScalarCount);
    }

    [Fact]
    public async Task Transaction_app_lock_returns_false_when_sp_getapplock_denies_the_lock()
    {
        var connection = new FakeDbConnection { ScalarResult = -1 };
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options;
        await using var db = new AppDbContext(options);
        await using var tx = await db.Database.BeginTransactionAsync();

        var acquired = await DatabaseAppLock.TryAcquireTransactionAsync(db, "padelclub:orders", CancellationToken.None);

        Assert.False(acquired);
    }

    [Fact]
    public async Task Transaction_app_lock_does_not_break_an_active_sqlite_transaction()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var acquired = await DatabaseAppLock.TryAcquireTransactionAsync(db, "padelclub:orders", CancellationToken.None);

        Assert.True(acquired);
        await tx.CommitAsync();
    }

    [Fact]
    public async Task Club_bookings_endpoint_includes_the_full_selected_local_day()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var localDate = new DateTime(2026, 12, 29);
        var seed = Seed.Club(db, localDate);
        var ownerUserId = await db.Clubs.Where(c => c.Id == seed.ClubId)
            .Select(c => c.RentalOwnerProfile.UserId).SingleAsync();

        var earlyId = await AddClubBookingAsync(db, seed, Seed.SlotStartUtc(localDate, 0).AddMinutes(30));
        var lateId = await AddClubBookingAsync(db, seed, Seed.SlotStartUtc(localDate.AddDays(1), 23));

        var controller = WithUser(new BookingsController(db, fixture.Bookings(db),
            new BookingQueryService(db, TimeProvider.System), new SlotService(db)), ownerUserId);
        var response = await controller.ClubBookings(seed.ClubId, localDate, localDate.AddDays(1),
            null, CancellationToken.None);

        var bookings = Assert.IsType<List<BookingDto>>(response.Value);
        Assert.Equal(new[] { earlyId, lateId }, bookings.Select(b => b.Id).OrderBy(id => id));
    }

    private static async Task<int> AddClubBookingAsync(TestAppDbContext db, ClubFixture seed, DateTime startUtc)
    {
        var slot = new CourtTimeSlot
        {
            CourtId = seed.CourtId,
            StartTime = startUtc,
            EndTime = startUtc.AddHours(1),
            Status = CourtSlotStatus.Booked
        };
        var booking = new CourtBooking
        {
            CourtTimeSlot = slot,
            BookerPlayerProfileId = seed.PlayerAProfileId,
            TotalPrice = 1_000_000m,
            MinimumRequiredPayment = 500_000m,
            PaymentMode = BookingPaymentMode.FullPayment,
            Status = CourtBookingStatus.Confirmed,
            CreatedAt = startUtc,
            HoldExpiresAt = startUtc,
            ConfirmedAt = startUtc
        };
        db.CourtBookings.Add(booking);
        await db.SaveChangesAsync();
        return booking.Id;
    }

    [Fact]
    public void Orders_mine_query_translates_on_sql_server()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(new FakeDbConnection())
            .Options;
        using var db = new AppDbContext(options);
        var wallets = new WalletService(db);
        var controller = new OrdersController(db, wallets,
            new PaymentService(new FakeGateway(), Options.Create(new PaymentOptions())),
            new OrderService(db, wallets), new PaymentGatewayFactory(
                new[] { new FakeGateway() }, Options.Create(new PaymentOptions())),
            Options.Create(new PaymentOptions()), new IdempotencyService(db));

        var sql = controller.MineQuery(7).ToQueryString();

        Assert.Contains("SELECT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("TOP", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Guest_review_is_pending_until_approved_and_histogram_is_accurate()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var reviews = new ReviewService(db, TimeProvider.System);

        var first = await reviews.SubmitAsync("club", seed.ClubId,
            new SubmitReviewDto { Rating = 5, Comment = "<script>alert(1)</script>عالی بود" }, "hash-a", CancellationToken.None);
        Assert.True(first.Ok);
        Assert.Equal("Pending", first.Value!.Status);

        var duplicate = await reviews.SubmitAsync("club", seed.ClubId,
            new SubmitReviewDto { Rating = 4, Comment = "دوباره" }, "hash-a", CancellationToken.None);
        Assert.Equal(429, duplicate.Status);
        Assert.Equal("REVIEW_RATE_LIMITED", duplicate.Code);

        var bot = await reviews.SubmitAsync("club", seed.ClubId,
            new SubmitReviewDto { Rating = 1, Comment = "spam", Honeypot = "filled" }, "hash-bot", CancellationToken.None);
        Assert.True(bot.Ok);
        Assert.Equal(0, bot.Value!.Id);
        Assert.Equal(1, await db.ClubReviews.CountAsync());

        var pendingList = await reviews.GetApprovedAsync("club", seed.ClubId, 1, 10, CancellationToken.None);
        Assert.Equal(0, pendingList.Value!.Total);
        Assert.Null(pendingList.Value.AverageRating);

        var approved = await reviews.ModerateAsync("club", first.Value.Id, "approve", CancellationToken.None);
        Assert.True(approved.Ok);
        Assert.Equal("Approved", approved.Value!.Status);

        var second = await reviews.SubmitAsync("club", seed.ClubId,
            new SubmitReviewDto { Rating = 3, Comment = "خوب" }, "hash-c", CancellationToken.None);
        await reviews.ModerateAsync("club", second.Value!.Id, "approve", CancellationToken.None);

        var summary = await reviews.GetSummaryAsync("club", seed.ClubId, CancellationToken.None);
        Assert.Equal(4.0, summary.Value!.AverageRating);
        Assert.Equal(2, summary.Value.ReviewCount);
        Assert.Equal(1, summary.Value.Histogram["5"]);
        Assert.Equal(1, summary.Value.Histogram["3"]);
        Assert.Equal(0, summary.Value.Histogram["1"]);

        var list = await reviews.GetApprovedAsync("club", seed.ClubId, 1, 10, CancellationToken.None);
        Assert.Equal(2, list.Value!.Total);
        Assert.DoesNotContain("<script", list.Value.Items.Single(i => i.Rating == 5).Comment);
        Assert.Equal("بازیکن مهمان", list.Value.Items.First().AuthorName);
        Assert.Equal(2, await db.ClubReviews.CountAsync());

        await using var verify = fixture.Create();
        var club = await verify.Clubs.SingleAsync(c => c.Id == seed.ClubId);
        Assert.Equal(4.0, club.AverageRating);
        Assert.Equal(2, club.RatingCount);
    }

    [Fact]
    public async Task Cart_merge_dedupes_slots_caps_stock_and_checkout_creates_holds()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var localDate = DateTime.UtcNow.AddDays(7).Date;
        var seed = Seed.Club(db, localDate);
        var product = new Product
        {
            ClubId = seed.ClubId, Name = "Bottle", Category = ProductCategory.Accessory,
            Price = 200_000m, StockQuantity = 2, IsActive = true, RowVersion = new byte[8]
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var profileId = seed.PlayerAProfileId;
        var userId = await db.PlayerProfiles.Where(p => p.Id == profileId).Select(p => p.UserId).SingleAsync();
        var cart = new CartService(db, new SlotService(db), fixture.Bookings(db), TimeProvider.System);
        var dateText = localDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var court = await db.Courts.SingleAsync(c => c.Id == seed.CourtId);
        var slot = new GuestCartItemDto
        {
            CourtId = seed.CourtId, Date = dateText, StartTime = "10:00", UnitPrice = court.HourlyRate
        };
        var merged = await cart.MergeGuestCartAsync(profileId, new CartMergeDto
        {
            Items = new List<GuestCartItemDto>
            {
                slot,
                slot,
                new GuestCartItemDto { ProductId = product.Id, ClubId = seed.ClubId, Quantity = 5, UnitPrice = 150_000m }
            }
        }, CancellationToken.None);

        Assert.Equal(2, merged.Items.Count);
        Assert.Single(merged.Items, i => i.Kind == "Slot" || i.CourtId == seed.CourtId);
        var productItem = merged.Items.Single(i => i.ProductId == product.Id);
        Assert.Equal(2, productItem.Quantity);
        Assert.Contains(merged.Warnings, w => w.Code == "OUT_OF_STOCK");
        Assert.Contains(merged.Warnings, w => w.Code == "PRICE_CHANGED");
        Assert.Equal(court.HourlyRate + 2 * product.Price, merged.Subtotal);

        var checkout = await cart.CheckoutAsync(userId, profileId,
            new CheckoutDto { DeliveryAddress = "تهران، خیابان آزادی" }, CancellationToken.None);
        Assert.True(checkout.Ok, $"{checkout.Status} {checkout.Code} {checkout.Message}");
        var checkedOutSlot = Assert.Single(checkout.Value!.CourtSlots);
        Assert.Equal(court.Name, checkedOutSlot.CourtName);
        Assert.False(string.IsNullOrWhiteSpace(checkedOutSlot.CourtName));
        Assert.Single(checkout.Value!.Items);
        Assert.Equal(court.HourlyRate + 2 * product.Price, checkout.Value!.TotalAmount);

        await using var verify = fixture.Create();
        var order = await verify.Orders.Include(o => o.Items).SingleAsync(o => o.Id == checkout.Value!.OrderId);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Single(order.Items);
        Assert.Equal(2, order.Items.Single().Quantity);
        var storeCart = await verify.Carts.SingleAsync(c => c.PlayerProfileId == profileId);
        Assert.Equal(CartStatus.CheckedOut, storeCart.Status);
        var hold = await verify.CourtBookings.SingleAsync(b => b.CourtTimeSlotId == checkout.Value!.CourtSlots.Single().CourtBookingId
            || b.Id == checkout.Value!.CourtSlots.Single().CourtBookingId);
        Assert.Equal(CourtBookingStatus.PendingPayment, hold.Status);
        Assert.True(hold.HoldExpiresAt > DateTime.UtcNow);
    }

    [Fact]
    public async Task Court_only_cart_checks_out_without_delivery_address_and_handles_midnight_slot()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var localDate = DateTime.UtcNow.AddDays(7).Date;
        var seed = Seed.Club(db, localDate);
        var opening = await db.OpeningHours.SingleAsync(h => h.ClubId == seed.ClubId && h.DayOfWeek == localDate.DayOfWeek);
        opening.OpenTime = TimeSpan.FromHours(23);
        opening.CloseTime = TimeSpan.Zero;
        await db.SaveChangesAsync();

        var profileId = seed.PlayerAProfileId;
        var userId = await db.PlayerProfiles.Where(p => p.Id == profileId).Select(p => p.UserId).SingleAsync();
        var cart = new CartService(db, new SlotService(db), fixture.Bookings(db), TimeProvider.System);
        var dateText = localDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var merged = await cart.MergeGuestCartAsync(profileId, new CartMergeDto
        {
            Items = new List<GuestCartItemDto>
            {
                new() { CourtId = seed.CourtId, Date = dateText, StartTime = "23:00" }
            }
        }, CancellationToken.None);

        Assert.DoesNotContain(merged.Warnings, w => w.Code == "SLOT_UNAVAILABLE");
        var cartItem = Assert.Single(merged.Items);
        var startUtc = Seed.SlotStartUtc(localDate, 23);
        Assert.Equal(startUtc, cartItem.StartTime);
        Assert.Equal(startUtc.AddHours(1), cartItem.EndTime);

        var checkout = await cart.CheckoutAsync(userId, profileId,
            new CheckoutDto { DeliveryAddress = null }, CancellationToken.None);
        Assert.True(checkout.Ok, $"{checkout.Status} {checkout.Code} {checkout.Message}");
        Assert.Null(checkout.Value!.DeliveryAddress);
        var slot = Assert.Single(checkout.Value.CourtSlots);
        var court = await db.Courts.SingleAsync(c => c.Id == seed.CourtId);
        Assert.Equal(court.Name, slot.CourtName);
        Assert.Equal(startUtc, slot.StartTime);
        Assert.Equal(startUtc.AddHours(1), slot.EndTime);
    }

    [Fact]
    public async Task Zero_trust_checkout_validation_rejects_price_tampering_and_unavailable_slots()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var localDate = DateTime.UtcNow.AddDays(7).Date;
        var seed = Seed.Club(db, localDate);
        var product = new Product
        {
            ClubId = seed.ClubId, Name = "Grip", Category = ProductCategory.Accessory,
            Price = 100_000m, StockQuantity = 3, IsActive = true, RowVersion = new byte[8]
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var profileId = seed.PlayerAProfileId;
        var userId = await db.PlayerProfiles.Where(p => p.Id == profileId).Select(p => p.UserId).SingleAsync();
        var cart = new CartService(db, new SlotService(db), fixture.Bookings(db), TimeProvider.System);
        var dateText = localDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await cart.MergeGuestCartAsync(profileId, new CartMergeDto
        {
            Items = new List<GuestCartItemDto>
            {
                new() { CourtId = seed.CourtId, Date = dateText, StartTime = "11:00" },
                new() { ProductId = product.Id, ClubId = seed.ClubId, Quantity = 1 }
            }
        }, CancellationToken.None);
        var checkout = await cart.CheckoutAsync(userId, profileId,
            new CheckoutDto { DeliveryAddress = "تهران" }, CancellationToken.None);
        Assert.True(checkout.Ok, $"{checkout.Status} {checkout.Code} {checkout.Message}");

        await using (var tamper = fixture.Create())
        {
            var p = await tamper.Products.SingleAsync(x => x.Id == product.Id);
            p.Price = 180_000m;
            await tamper.SaveChangesAsync();
        }
        await using (var verifyDb = fixture.Create())
        {
            var order = await verifyDb.Orders.SingleAsync(o => o.Id == checkout.Value!.OrderId);
            var orders = new OrderService(verifyDb, new WalletService(verifyDb), new SlotService(verifyDb));
            var priceCheck = await orders.ValidateForPaymentAsync(order, CancellationToken.None);
            Assert.False(priceCheck.Ok);
            Assert.Equal(409, priceCheck.Status);
            Assert.Equal("PRICE_CHANGED", priceCheck.Code);
        }

        await using (var restore = fixture.Create())
        {
            var p = await restore.Products.SingleAsync(x => x.Id == product.Id);
            p.Price = 100_000m;
            var booking = await restore.CourtBookings.SingleAsync(b => b.Id == checkout.Value!.CourtSlots.Single().CourtBookingId);
            booking.HoldExpiresAt = DateTime.UtcNow.AddMinutes(-5);
            await restore.SaveChangesAsync();
        }
        await using (var verifyDb = fixture.Create())
        {
            var order = await verifyDb.Orders.SingleAsync(o => o.Id == checkout.Value!.OrderId);
            var orders = new OrderService(verifyDb, new WalletService(verifyDb), new SlotService(verifyDb));
            var slotCheck = await orders.ValidateForPaymentAsync(order, CancellationToken.None);
            Assert.False(slotCheck.Ok);
            Assert.Equal(409, slotCheck.Status);
            Assert.Equal("SLOT_UNAVAILABLE", slotCheck.Code);

            await orders.ReleaseCourtHoldsAsync(order, CourtBookingStatus.CancelledByUser, CancellationToken.None);
            await verifyDb.SaveChangesAsync();
            var booking = await verifyDb.CourtBookings.SingleAsync(b => b.Id == checkout.Value!.CourtSlots.Single().CourtBookingId);
            Assert.Equal(CourtBookingStatus.CancelledByUser, booking.Status);
        }
    }

    [Fact]
    public async Task Avatar_pipeline_reencodes_square_strips_payloads_and_blocks_bad_uploads()
    {
        using var env = new TempWebEnvironment();
        var files = new FileManager(env);
        var jpeg = MakeJpeg(800, 400);
        var withTrailer = jpeg.Concat(Encoding.ASCII.GetBytes("GPS_SECRET_TRAILER")).ToArray();
        var url = await files.SaveAvatarAsync(MakeForm(withTrailer, "photo.jpg", "image/jpeg"));
        Assert.StartsWith("/uploads/avatars/", url);
        Assert.True(url.EndsWith(".webp") || url.EndsWith(".jpg"));
        var path = DiskPath(env, url);
        Assert.True(File.Exists(path));
        var saved = await File.ReadAllBytesAsync(path);
        Assert.True(saved.Length <= 2 * 1024 * 1024);
        Assert.DoesNotContain("GPS_SECRET_TRAILER", Encoding.ASCII.GetString(saved));
        using (var codec = SKCodec.Create(path))
        {
            Assert.NotNull(codec);
            Assert.Equal(ImageProcessingService.AvatarSize, codec!.Info.Width);
            Assert.Equal(ImageProcessingService.AvatarSize, codec.Info.Height);
        }

        var disguisedSvg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>");
        await Assert.ThrowsAsync<ArgumentException>(() =>
            files.SaveAvatarAsync(MakeForm(disguisedSvg, "avatar.png", "image/png")));
        var disguisedHtml = Encoding.UTF8.GetBytes("<html><body><script>alert(1)</script></body></html>");
        await Assert.ThrowsAsync<ArgumentException>(() =>
            files.SaveAvatarAsync(MakeForm(disguisedHtml, "avatar.jpg", "image/jpeg")));
        var oversized = new byte[5 * 1024 * 1024 + 1];
        await Assert.ThrowsAsync<ArgumentException>(() =>
            files.SaveAvatarAsync(MakeForm(oversized, "big.jpg", "image/jpeg")));

        var secondUrl = await files.SaveAvatarAsync(MakeForm(jpeg, "second.jpg", "image/jpeg"));
        var secondPath = DiskPath(env, secondUrl);
        Assert.True(await files.DeleteAvatarAsync(url));
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(secondPath));

        var sentinel = Path.Combine(env.WebRootPath, "uploads", "secret.txt");
        await File.WriteAllTextAsync(sentinel, "keep");
        Assert.False(await files.DeleteAvatarAsync("/uploads/avatars/../secret.txt"));
        Assert.True(File.Exists(sentinel));
        Assert.False(await files.DeleteAvatarAsync("/uploads/avatars/../../secret.txt"));
        Assert.True(await files.DeleteAvatarAsync(secondUrl + "?v=123"));
        Assert.False(File.Exists(secondPath));
    }

    [Fact]
    public async Task Profile_avatar_endpoint_persists_versions_and_deletes_previous_file()
    {
        using var fixture = new TestDb();
        using var env = new TempWebEnvironment();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var files = new FileManager(env);
        var profile = await db.PlayerProfiles.AsNoTracking().SingleAsync(p => p.Id == seed.PlayerAProfileId);
        var controller = WithUser(new ProfileController(db, files, new FixedTimeProvider(Now)), profile.UserId);
        var jpeg = MakeJpeg(300, 300);

        var first = await controller.UploadAvatar(MakeForm(jpeg, "a.jpg", "image/jpeg"), CancellationToken.None);
        var state1 = Assert.IsType<AvatarStateDto>(Assert.IsType<OkObjectResult>(first.Result).Value);
        Assert.Contains("?v=", state1.AvatarUrl);
        Assert.Equal(Now, state1.AvatarUpdatedAt);
        var saved1 = await db.PlayerProfiles.AsNoTracking().SingleAsync(p => p.Id == profile.Id);
        Assert.Equal(AvatarUrls.StripVersion(state1.AvatarUrl), saved1.AvatarUrl);
        var path1 = DiskPath(env, saved1.AvatarUrl!);
        Assert.True(File.Exists(path1));

        var second = await controller.UploadAvatar(MakeForm(jpeg, "b.jpg", "image/jpeg"), CancellationToken.None);
        Assert.IsType<OkObjectResult>(second.Result);
        var saved2 = await db.PlayerProfiles.AsNoTracking().SingleAsync(p => p.Id == profile.Id);
        var path2 = DiskPath(env, saved2.AvatarUrl!);
        Assert.True(File.Exists(path2));
        Assert.False(File.Exists(path1));

        var deleted = await controller.DeleteAvatar(CancellationToken.None);
        var state3 = Assert.IsType<AvatarStateDto>(Assert.IsType<OkObjectResult>(deleted.Result).Value);
        Assert.Null(state3.AvatarUrl);
        var saved3 = await db.PlayerProfiles.AsNoTracking().SingleAsync(p => p.Id == profile.Id);
        Assert.Null(saved3.AvatarUrl);
        Assert.Equal(Now, saved3.AvatarUpdatedAt);
        Assert.False(File.Exists(path2));
    }

    [Fact]
    public async Task Icon_upload_sanitizes_safe_svg_and_rejects_unsafe_or_malformed_files()
    {
        const string safeSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><rect width=\"24\" height=\"24\" fill=\"#000\"/></svg>";
        var sanitized = SvgSanitizer.Sanitize(safeSvg, 512 * 1024);
        var sanitizedText = Encoding.UTF8.GetString(sanitized);
        Assert.Contains("<svg", sanitizedText);
        Assert.DoesNotContain("script", sanitizedText, StringComparison.OrdinalIgnoreCase);

        var unsafeInputs = new[]
        {
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><foreignObject><body/></foreignObject></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"https://evil.example\"><rect/></a></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"><image xlink:href=\"https://evil.example/x.png\"/></svg>"
        };
        foreach (var input in unsafeInputs)
            Assert.Throws<ArgumentException>(() => SvgSanitizer.Sanitize(input, 512 * 1024));

        using var env = new TempWebEnvironment();
        var files = new FileManager(env);
        var url = await files.SaveIconAsync(MakeForm(sanitized, "icon.svg", "image/svg+xml"));
        Assert.StartsWith("/uploads/icons/", url);
        Assert.EndsWith(".svg", url);
        var path = DiskPath(env, url);
        Assert.True(File.Exists(path));
        Assert.True(await files.DeleteAsync(url));
        Assert.False(File.Exists(path));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            files.SaveIconAsync(MakeForm(Encoding.UTF8.GetBytes(unsafeInputs[0]), "bad.svg", "image/svg+xml")));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            files.SaveIconAsync(MakeForm(Encoding.UTF8.GetBytes("<html><body>not svg</body></html>"), "fake.svg", "image/svg+xml")));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            files.SaveIconAsync(MakeForm(MakeJpeg(20, 20), "icon.png", "image/png")));
        Assert.False(Directory.Exists(Path.Combine(env.WebRootPath, "uploads", "icons"))
            && Directory.EnumerateFiles(Path.Combine(env.WebRootPath, "uploads", "icons")).Any());
    }

    [Fact]
    public async Task Footer_cms_serves_seeded_defaults_and_invalidates_public_cache_on_admin_update()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var adminUserId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerAProfileId).Select(p => p.UserId).SingleAsync();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var publicController = Anon(new FooterController(db, cache));
        var first = (await publicController.Get(CancellationToken.None)).Value!;
        Assert.Equal(3, first.Pillars.Count);
        Assert.Equal(4, first.Columns.Count);
        Assert.Equal("کلیه حقوق این سرویس متعلق به فیکسه است.", first.Settings.CopyrightText);
        Assert.True(string.IsNullOrWhiteSpace(first.Settings.SupportPhone));
        Assert.Contains(first.Columns, c => c.Title == "فیکسه" && c.Links.Count == 5);

        var admin = WithUser(new AdminFooterController(db, cache, new FixedTimeProvider(Now)), adminUserId, AppRoles.Admin);
        var update = await admin.UpdateSettings(new FooterSettingsUpsertDto
        {
            BrandName = "فیکسه",
            CopyrightText = "متن آزمایشی فوتر",
            SeoLinksVisibleCount = 10
        }, CancellationToken.None);
        Assert.IsType<OkObjectResult>(update.Result);
        var second = (await publicController.Get(CancellationToken.None)).Value!;
        Assert.Equal("متن آزمایشی فوتر", second.Settings.CopyrightText);
        Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.Action == "footer.settings.update"));
    }

    [Fact]
    public async Task Time_slot_groups_are_seeded_ordered_and_bulk_generate_avoids_duplicates()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var adminUserId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerAProfileId).Select(p => p.UserId).SingleAsync();
        var publicController = Anon(new TimeSlotController(db));
        var publicResult = Assert.IsType<OkObjectResult>((await publicController.Get(CancellationToken.None)).Result);
        var groups = Assert.IsType<List<TimeSlotGroupDto>>(publicResult.Value);
        Assert.Equal(4, groups.Count);
        Assert.Equal(new[] { "morning", "noon", "afternoon", "night" }, groups.Select(g => g.Slug).ToArray());
        Assert.Equal(new[] { "06:00", "07:00", "08:00", "09:00", "10:00", "11:00" }, groups[0].Slots.Select(s => s.Time).ToArray());
        Assert.Equal(new[] { "20:00", "21:00", "22:00", "23:00" }, groups[3].Slots.Select(s => s.Time).ToArray());
        Assert.Equal("00:00", groups[3].Slots.Single(s => s.Time == "23:00").EndTime);

        var admin = WithUser(new AdminTimeSlotGroupsController(db, new FixedTimeProvider(Now)), adminUserId, AppRoles.Admin);
        var bulk = await admin.BulkGenerate(1, new BulkGenerateSlotsDto { StartHour = 5, EndHour = 8 }, CancellationToken.None);
        var result = Assert.IsType<BulkGenerateResultDto>(Assert.IsType<OkObjectResult>(bulk.Result).Value);
        Assert.Equal(1, result.Created);
        Assert.Equal(2, result.Skipped);
        Assert.Contains(result.Slots, s => s.Time == "05:00" && s.EndTime == "06:00");

        var again = await admin.BulkGenerate(1, new BulkGenerateSlotsDto { StartHour = 5, EndHour = 8 }, CancellationToken.None);
        var result2 = Assert.IsType<BulkGenerateResultDto>(Assert.IsType<OkObjectResult>(again.Result).Value);
        Assert.Equal(0, result2.Created);
        Assert.Equal(3, result2.Skipped);
        Assert.Equal(7, await db.TimeSlots.CountAsync(s => s.GroupId == 1));
        Assert.Equal(2, await db.AuditLogs.CountAsync(a => a.Action == "timeslot.group.bulk_generate"));

        var nightSlot = await db.TimeSlots.SingleAsync(s => s.Time == "23:00" && s.GroupId == 4);
        var midnightUpdate = await admin.UpdateSlot(nightSlot.Id, new TimeSlotUpsertDto
        {
            Time = "23:00", EndTime = "00:00", Label = "23:00 تا 00:00", SortOrder = nightSlot.SortOrder, IsActive = true
        }, CancellationToken.None);
        var updated = Assert.IsType<TimeSlotDto>(Assert.IsType<OkObjectResult>(midnightUpdate.Result).Value);
        Assert.Equal("00:00", updated.EndTime);

        var invalidRange = await admin.UpdateSlot(nightSlot.Id, new TimeSlotUpsertDto
        {
            Time = "22:00", EndTime = "21:00", SortOrder = nightSlot.SortOrder, IsActive = true
        }, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(invalidRange.Result).StatusCode);
    }

    [Fact]
    public async Task Batch_availability_returns_live_counts_in_constant_query_count()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var localDate = DateTime.UtcNow.AddDays(7).Date;
        var seed = Seed.Club(db, localDate);
        var court2 = new Court { ClubId = seed.ClubId, Name = "Court 2", HourlyRate = 1_000_000m, IsActive = true };
        var court3 = new Court { ClubId = seed.ClubId, Name = "Court 3", HourlyRate = 1_000_000m, IsActive = true };
        db.Courts.AddRange(court2, court3);
        await db.SaveChangesAsync();

        var hold = await fixture.Bookings(db).CreateOrderCourtHoldAsync(
            seed.PlayerAProfileId, seed.CourtId, Seed.SlotStartUtc(localDate, 10), null, null, CancellationToken.None);
        Assert.True(hold.Ok, $"{hold.Status} {hold.Code} {hold.Message}");
        await db.SaveChangesAsync();

        await using var verify = fixture.Create();
        var counts = await new SlotService(verify).GetBatchAvailableCountsAsync(
            new[] { seed.CourtId, court2.Id, court3.Id }, localDate, null, CancellationToken.None);
        Assert.Equal(14, counts[seed.CourtId]);
        Assert.Equal(15, counts[court2.Id]);
        Assert.Equal(15, counts[court3.Id]);

        var timeFiltered = await new SlotService(verify).GetBatchAvailableCountsAsync(
            new[] { seed.CourtId, court2.Id }, localDate, "10:00", CancellationToken.None);
        Assert.Equal(0, timeFiltered[seed.CourtId]);
        Assert.Equal(1, timeFiltered[court2.Id]);

        var counter = new CountingCommandInterceptor();
        var options = new DbContextOptionsBuilder<AppDbContext>(fixture.Options).AddInterceptors(counter).Options;
        await using var counted = new TestAppDbContext(options);
        await new SlotService(counted).GetBatchAvailableCountsAsync(
            new[] { seed.CourtId, court2.Id, court3.Id }, localDate, null, CancellationToken.None);
        var queriesForThree = counter.Count;
        counter.Reset();
        await new SlotService(counted).GetBatchAvailableCountsAsync(
            new[] { seed.CourtId }, localDate, null, CancellationToken.None);
        var queriesForOne = counter.Count;
        Assert.Equal(queriesForOne, queriesForThree);
        Assert.True(queriesForThree <= 12, $"batch availability issued {queriesForThree} queries");
    }

    [Fact]
    public async Task Cart_remove_endpoint_deletes_only_the_requested_item()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var first = new Product
        {
            ClubId = seed.ClubId, Name = "Bottle", Category = ProductCategory.Accessory,
            Price = 90_000m, StockQuantity = 5, IsActive = true, RowVersion = new byte[8]
        };
        var second = new Product
        {
            ClubId = seed.ClubId, Name = "Cap", Category = ProductCategory.Apparel,
            Price = 120_000m, StockQuantity = 5, IsActive = true, RowVersion = new byte[8]
        };
        db.Products.AddRange(first, second);
        await db.SaveChangesAsync();

        var profileId = seed.PlayerAProfileId;
        var userId = await db.PlayerProfiles.Where(p => p.Id == profileId).Select(p => p.UserId).SingleAsync();
        var service = new CartService(db, new SlotService(db), fixture.Bookings(db), TimeProvider.System);
        await service.MergeGuestCartAsync(profileId, new CartMergeDto
        {
            Items = new List<GuestCartItemDto>
            {
                new() { ProductId = first.Id, ClubId = seed.ClubId, Quantity = 1 },
                new() { ProductId = second.Id, ClubId = seed.ClubId, Quantity = 1 }
            }
        }, CancellationToken.None);
        var cart = await service.GetAsync(profileId, CancellationToken.None);
        var toRemove = cart.Items.Single(i => i.ProductId == first.Id);
        var keep = cart.Items.Single(i => i.ProductId == second.Id);

        var controller = WithUser(new CartController(db, service, new IdempotencyService(db)), userId);
        var response = await controller.Remove(toRemove.Id, CancellationToken.None);
        Assert.IsType<OkObjectResult>(response);
        db.ChangeTracker.Clear();
        Assert.False(await db.CartItems.AnyAsync(i => i.Id == toRemove.Id));
        Assert.True(await db.CartItems.AnyAsync(i => i.Id == keep.Id));
    }

    private static byte[] MakeJpeg(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
            canvas.Clear(new SKColor(30, 120, 200));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    private static FormFile MakeForm(byte[] bytes, string fileName, string contentType)
        => new(new MemoryStream(bytes), 0, bytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary { ["Content-Type"] = contentType }
        };

    private static string DiskPath(TempWebEnvironment env, string url)
        => Path.Combine(env.WebRootPath, url.Split('?')[0].TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    private sealed class TempWebEnvironment : IWebHostEnvironment, IDisposable
    {
        private readonly string _tempRoot;

        public string ApplicationName { get; set; } = "PadelClub.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; }
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; }
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        public TempWebEnvironment()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "fixeh-tests-" + Guid.NewGuid().ToString("N"));
            WebRootPath = Path.Combine(_tempRoot, "wwwroot");
            ContentRootPath = _tempRoot;
            Directory.CreateDirectory(WebRootPath);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, true);
        }
    }

    [Fact]
    public async Task OpenApi_contract_matches_implemented_routes_and_checkout_schema()
    {
        using var env = new TempWebEnvironment { ApplicationName = typeof(OrdersController).Assembly.GetName().Name! };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IWebHostEnvironment>(env);
        services.AddSingleton<IHostEnvironment>(env);
        services.AddControllers().AddApplicationPart(typeof(OrdersController).Assembly);
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "PadelClub API",
                Version = "v1",
                Description = """
                    واحد پول همهٔ مبالغ: تومان (Toman). درگاه زرین‌پال مقدار را به ریال تبدیل می‌کند (×۱۰).

                    مقادیر OrderStatus:
                    Pending = 1, Paid = 2, Delivered = 3, Cancelled = 4,
                    Refunded = 5, PartiallyPaid = 6, Expired = 7

                    مقادیر PaymentTransactionStatus: Pending = 1, Verified = 2, Failed = 3
                    مقادیر GroupPaymentStatus: Pending = 1, Completed = 2, Cancelled = 3, Expired = 4

                    درخواست‌های مالی (checkout، order pay، group-share pay) هدر اختیاری Idempotency-Key می‌پذیرند:
                    همان کاربر + همان کلید + همان بدنه، نتیجهٔ اصلی را برمی‌گرداند؛ همان کلید با بدنهٔ متفاوت 409.
                    """
            });
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Enter your JWT token"
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
            });
        });

        await using var provider = services.BuildServiceProvider();
        var generatedDoc = provider.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        using var textWriter = new StringWriter();
        var jsonWriter = new OpenApiJsonWriter(textWriter);
        generatedDoc.SerializeAs(OpenApiSpecVersion.OpenApi3_0, jsonWriter);
        await jsonWriter.FlushAsync();
        var generated = JsonNode.Parse(textWriter.ToString())!;

        // بازنویسی Docs/openapi.json اگر تغییر کرده باشد (تولید خودکار قرارداد)
        var outDir = new DirectoryInfo(AppContext.BaseDirectory);
        while (outDir is not null && !File.Exists(Path.Combine(outDir.FullName, "PadelClub", "Docs", "openapi.json")))
            outDir = outDir.Parent;
        Assert.NotNull(outDir);
        var openApiPath = Path.Combine(outDir!.FullName, "PadelClub", "Docs", "openapi.json");
        var generatedPretty = JsonNode.Parse(textWriter.ToString())!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        var existingPretty = (await File.ReadAllTextAsync(openApiPath)).TrimEnd();
        if (existingPretty != generatedPretty.TrimEnd())
            await File.WriteAllTextAsync(openApiPath, generatedPretty + Environment.NewLine);

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PadelClub", "Docs", "openapi.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var committed = JsonNode.Parse(
            await File.ReadAllTextAsync(Path.Combine(dir!.FullName, "PadelClub", "Docs", "openapi.json")))!;

        Assert.True(JsonNode.DeepEquals(committed, generated),
            "PadelClub/Docs/openapi.json is stale; regenerate it from the running app's /swagger/v1/swagger.json");

        var paths = committed["paths"]!.AsObject();
        var specOps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, item) in paths)
            foreach (var (method, _) in item!.AsObject())
                specOps.Add($"{method.ToUpperInvariant()} {NormalizeRoute(path)}");

        var descriptors = provider.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items;
        var routeOps = new List<string>();
        foreach (var action in descriptors.OfType<ControllerActionDescriptor>())
        {
            var template = action.AttributeRouteInfo?.Template;
            if (template is null) continue;
            template = template.Replace("[controller]", action.ControllerName, StringComparison.OrdinalIgnoreCase)
                .Replace("[action]", action.ActionName, StringComparison.OrdinalIgnoreCase);
            foreach (var httpMethod in (action.ActionConstraints ?? Array.Empty<IActionConstraintMetadata>())
                         .OfType<HttpMethodActionConstraint>()
                         .SelectMany(c => c.HttpMethods))
                routeOps.Add($"{httpMethod.ToUpperInvariant()} {NormalizeRoute(template)}");
        }
        Assert.NotEmpty(routeOps);
        Assert.All(routeOps, op => Assert.Contains(op, specOps));

        var checkout = paths["/api/cart/checkout"]!["post"]!;
        var checkoutSchema = SchemaFor(checkout["responses"]!["200"]!["content"]!["application/json"]!["schema"]!, committed);
        var checkoutProps = checkoutSchema["properties"]!.AsObject();
        Assert.True(checkoutProps.ContainsKey("deliveryAddress"));
        Assert.True(checkoutProps.ContainsKey("courtSlots"));
        var courtSlots = checkoutProps["courtSlots"]!;
        var slotSchema = courtSlots["items"]?["$ref"] is not null
            ? SchemaFor(courtSlots["items"]!, committed)
            : courtSlots["items"]!.AsObject();
        var slotProps = slotSchema["properties"]!.AsObject();
        Assert.True(slotProps.ContainsKey("courtName"));
        Assert.True(slotProps.ContainsKey("startTime"));
        Assert.True(slotProps.ContainsKey("endTime"));
        Assert.NotNull(committed["components"]!["securitySchemes"]!["Bearer"]);
    }

    private static string NormalizeRoute(string route)
    {
        var normalized = System.Text.RegularExpressions.Regex.Replace(route, @"\{([^}:]+):[^}]+\}", "{$1}");
        normalized = "/" + normalized.Trim('/');
        return normalized.ToLowerInvariant();
    }

    private static JsonObject SchemaFor(JsonNode schemaNode, JsonNode document)
    {
        var reference = schemaNode["$ref"]?.GetValue<string>();
        if (reference is null) return schemaNode.AsObject();
        var name = reference.Split('/').Last();
        return document["components"]!["schemas"]![name]!.AsObject();
    }

    private sealed class CountingCommandInterceptor : DbCommandInterceptor
    {
        public int Count { get; private set; }
        public void Reset() => Count = 0;

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Count++;
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            return ValueTask.FromResult(result);
        }
    }
}
