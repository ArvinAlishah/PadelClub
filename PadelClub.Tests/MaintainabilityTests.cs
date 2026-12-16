using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using PadelClub.Common;
using PadelClub.Controllers;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

// رگرسیون M7/M11/S1/M13: کش توزیع‌شده، بازپرداخت جزئی، قالب خطای Validation و TimeProvider
public class MaintainabilityTests
{
    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _now;
        public FixedTimeProvider(DateTime utcNow) => _now = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
        public override DateTimeOffset GetUtcNow() => _now;
    }

    [Fact]
    public async Task Login_role_selection_ticket_round_trips_through_distributed_cache()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, DateTime.UtcNow.AddDays(3).Date);

        var passwords = new PasswordService();
        var user = await db.Users.SingleAsync(u => u.Mobile == "09120000011");
        user.PasswordHash = passwords.Hash("Password123");
        var role1 = await db.Roles.SingleAsync(r => r.DisplayName == "Player");
        var role2 = await db.Roles.SingleAsync(r => r.DisplayName == "ClubOwner");
        db.AddRange(
            new UserRoleEntity { UserId = user.Id, RoleId = role1.Id },
            new UserRoleEntity { UserId = user.Id, RoleId = role2.Id });
        await db.SaveChangesAsync();

        var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var tokens = new TokenService(Options.Create(new JwtOptions
        {
            Secret = "test-secret-key-that-is-long-enough-1234567890"
        }));
        AuthController Controller() => new(db, tokens, passwords, cache, new NoopFileManager())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var login = await Controller().Login(new LoginDto { Mobile = user.Mobile, Password = "Password123" }, CancellationToken.None);
        var loginValue = Assert.IsType<LoginResponse>(login.Value);
        Assert.True(loginValue.RequiresRoleSelection);
        Assert.NotNull(loginValue.Ticket);

        var selected = await Controller().SelectRole(new SelectRoleDto { Ticket = loginValue.Ticket!, Role = "Player" }, CancellationToken.None);
        var selectedValue = Assert.IsType<LoginResponse>(selected.Value);
        Assert.False(selectedValue.RequiresRoleSelection);
        Assert.Equal("Player", selectedValue.Role);
        Assert.False(string.IsNullOrEmpty(selectedValue.AccessToken));

        var reuse = await Controller().SelectRole(new SelectRoleDto { Ticket = loginValue.Ticket!, Role = "Player" }, CancellationToken.None);
        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(reuse.Result).Value);
        Assert.Equal("TICKET_INVALID", problem.Extensions["code"]);
    }

    [Fact]
    public async Task Partial_cancel_refund_marks_payment_partially_refunded_and_keeps_refund_record()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var localDate = DateTime.UtcNow.AddDays(7).Date;
        var seed = Seed.Club(db, localDate);
        var start = Seed.SlotStartUtc(localDate, 21);

        var create = await fixture.Bookings(db).CreateAsync(seed.PlayerAProfileId, new BookingCreateDto
        {
            CourtId = seed.CourtId, StartTime = start, PaymentMode = BookingPaymentMode.FullPayment
        }, CancellationToken.None);
        Assert.True(create.Ok, $"unexpected failure: {create.Status} {create.Code}");

        var booking = await db.CourtBookings.Include(b => b.Participants).SingleAsync(b => b.Id == create.Value);
        var participant = booking.Participants.Single(p => p.PlayerProfileId == seed.PlayerAProfileId);
        var userId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerAProfileId).Select(p => p.UserId).SingleAsync();
        booking.Status = CourtBookingStatus.Confirmed;
        participant.Status = BookingParticipantStatus.Paid;
        var payment = new Payment
        {
            BookingParticipantId = participant.Id, Amount = 1_000_000m, Status = PaymentStatus.Successful,
            Gateway = "Wallet", CreatedAt = DateTime.UtcNow, PaidAt = DateTime.UtcNow
        };
        db.Payments.Add(payment);
        db.Wallets.Add(new Wallet { UserId = userId, Balance = 0m, RowVersion = new byte[8], CreatedAt = DateTime.UtcNow });
        var snapshot = await db.BookingPriceSnapshots.SingleAsync(s => s.CourtBookingId == booking.Id);
        snapshot.CancellationPolicyJson = "[{\"MinHoursBeforeStart\":0,\"RefundPercent\":50}]";
        await db.SaveChangesAsync();

        await using var cancelDb = fixture.Create();
        var cancel = await fixture.Bookings(cancelDb).CancelAsync(booking.Id, userId, seed.PlayerAProfileId,
            CancelActor.Booker, CancellationToken.None);
        Assert.True(cancel.Ok, $"unexpected failure: {cancel.Status} {cancel.Code}");
        Assert.Equal(500_000m, cancel.Value);

        await using var verify = fixture.Create();
        var savedPayment = await verify.Payments.SingleAsync(p => p.Id == payment.Id);
        Assert.Equal(PaymentStatus.PartiallyRefunded, savedPayment.Status);
        var refund = await verify.Refunds.SingleAsync(r => r.PaymentId == payment.Id);
        Assert.Equal(500_000m, refund.Amount);
        var wallet = await verify.Wallets.SingleAsync(w => w.UserId == userId);
        Assert.Equal(500_000m, wallet.Balance);
        Assert.True(await verify.LedgerEntries.AnyAsync(l => l.IdempotencyKey == $"refund:payment:{payment.Id}:500000"));
    }

    [Fact]
    public void Validation_factory_uses_same_problem_details_envelope_as_controller_errors()
    {
        var http = new DefaultHttpContext { TraceIdentifier = "req-1" };
        var modelState = new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary();
        modelState.AddModelError("Title", "The Title field is required.");
        var context = new ActionContext(http, new RouteData(), new ActionDescriptor(), modelState);

        var problem = ApiErrors.Validation(context);

        Assert.Equal(400, problem.Status);
        Assert.Equal("VALIDATION_ERROR", problem.Extensions["code"]);
        Assert.Equal("req-1", problem.Extensions["traceId"]);
        Assert.Equal("https://padelclub.app/errors/validation-error", problem.Type);
        var details = Assert.IsType<Dictionary<string, string[]>>(problem.Extensions["details"]);
        Assert.Equal(new[] { "The Title field is required." }, details["Title"]);
    }

    [Fact]
    public async Task Booking_service_uses_injected_time_provider()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var actual = DateTime.UtcNow;
        var now = new DateTime(actual.Year, actual.Month, actual.Day, actual.Hour, actual.Minute, actual.Second,
            DateTimeKind.Utc);
        var localDate = now.AddDays(7).Date;
        var seed = Seed.Club(db, localDate);
        var start = Seed.SlotStartUtc(localDate, 12);

        var payments = new PaymentService(new FakeGateway(), Options.Create(new PaymentOptions()));
        var bookings = new BookingService(db, new SlotService(db), new WalletService(db), payments, new FixedTimeProvider(now));

        var create = await bookings.CreateAsync(seed.PlayerAProfileId, new BookingCreateDto
        {
            CourtId = seed.CourtId, StartTime = start, PaymentMode = BookingPaymentMode.FullPayment
        }, CancellationToken.None);
        Assert.True(create.Ok, $"unexpected failure: {create.Status} {create.Code}");

        var booking = await db.CourtBookings.SingleAsync(b => b.Id == create.Value);
        Assert.Equal(now, booking.CreatedAt);
        Assert.Equal(now.AddMinutes(BookingService.HoldMinutes), booking.HoldExpiresAt);
    }
}
