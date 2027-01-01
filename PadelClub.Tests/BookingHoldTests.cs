using Microsoft.EntityFrameworkCore;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

// رگرسیون رفع باگ: Hold معتبر کاربر دیگر نباید با رزرو جدید از بین برود
public class BookingHoldTests
{
    private static DateTime FutureLocalDate() => DateTime.UtcNow.AddDays(7).Date;

    private static BookingCreateDto Dto(int courtId, DateTime startUtc) => new()
    {
        CourtId = courtId,
        StartTime = startUtc,
        PaymentMode = BookingPaymentMode.FullPayment
    };

    // وضعیتی که رقابت دو درخواست هم‌زمان به جا می‌گذارد: ردیف اسلات آزاد است ولی یک Hold زنده روی آن وجود دارد
    private static CourtBooking LiveHold(TestAppDbContext db, int clubId, int profileId, CourtTimeSlot slot, DateTime now)
    {
        var booking = new CourtBooking
        {
            CourtTimeSlotId = slot.Id, BookerPlayerProfileId = profileId, TotalPrice = 1_000_000m,
            MinimumRequiredPayment = 500_000m, PaymentMode = BookingPaymentMode.FullPayment,
            Status = CourtBookingStatus.PendingPayment, CreatedAt = now.AddMinutes(-1),
            HoldExpiresAt = now.AddMinutes(BookingService.HoldMinutes)
        };
        db.Add(booking);
        db.SaveChanges();
        return booking;
    }

    [Fact]
    public async Task Second_user_cannot_take_a_slot_that_has_a_valid_hold()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var localDate = FutureLocalDate();
        var seed = Seed.Club(db, localDate);
        var start = Seed.SlotStartUtc(localDate, 18);
        var now = DateTime.UtcNow;

        var slot = new CourtTimeSlot
        {
            CourtId = seed.CourtId, StartTime = start, EndTime = start.AddHours(1),
            Status = CourtSlotStatus.Available     // همان چیزی که رقابت باقی می‌گذارد
        };
        db.Add(slot);
        await db.SaveChangesAsync();

        var first = LiveHold(db, seed.ClubId, seed.PlayerAProfileId, slot, now);

        var result = await fixture.Bookings(db).CreateAsync(seed.PlayerBProfileId, Dto(seed.CourtId, start), CancellationToken.None);

        Assert.Equal(409, result.Status);
        Assert.Equal("SLOT_UNAVAILABLE", result.Code);

        await using var verify = fixture.Create();
        var hold = await verify.CourtBookings.SingleAsync(b => b.Id == first.Id);
        Assert.Equal(CourtBookingStatus.PendingPayment, hold.Status);
        Assert.Equal(1, await verify.CourtBookings.CountAsync());
    }

    [Fact]
    public async Task Slot_with_expired_hold_is_reclaimed_and_expired_once()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var localDate = FutureLocalDate();
        var seed = Seed.Club(db, localDate);
        var start = Seed.SlotStartUtc(localDate, 19);

        var slot = new CourtTimeSlot
        {
            CourtId = seed.CourtId, StartTime = start, EndTime = start.AddHours(1), Status = CourtSlotStatus.Available
        };
        db.Add(slot);
        await db.SaveChangesAsync();

        var expired = new CourtBooking
        {
            CourtTimeSlotId = slot.Id, BookerPlayerProfileId = seed.PlayerAProfileId, TotalPrice = 1_000_000m,
            MinimumRequiredPayment = 500_000m, PaymentMode = BookingPaymentMode.FullPayment,
            Status = CourtBookingStatus.PendingPayment, CreatedAt = DateTime.UtcNow.AddMinutes(-30),
            HoldExpiresAt = DateTime.UtcNow.AddMinutes(-1)
        };
        db.Add(expired);
        await db.SaveChangesAsync();

        var result = await fixture.Bookings(db).CreateAsync(seed.PlayerBProfileId, Dto(seed.CourtId, start), CancellationToken.None);

        Assert.True(result.Ok, $"unexpected failure: {result.Status} {result.Code}");
        Assert.True(result.Ok);

        await using var verify = fixture.Create();
        var old = await verify.CourtBookings.SingleAsync(b => b.Id == expired.Id);
        Assert.Equal(CourtBookingStatus.Expired, old.Status);
        Assert.Equal(1, await verify.CourtBookings.CountAsync(b => b.Status == CourtBookingStatus.PendingPayment));
    }

    [Fact]
    public async Task Free_slot_is_still_bookable()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var localDate = FutureLocalDate();
        var seed = Seed.Club(db, localDate);
        var start = Seed.SlotStartUtc(localDate, 20);

        var result = await fixture.Bookings(db).CreateAsync(seed.PlayerAProfileId, Dto(seed.CourtId, start), CancellationToken.None);

        Assert.True(result.Ok, $"unexpected failure: {result.Status} {result.Code}");
        Assert.True(result.Ok);
    }

    // رقابت واقعی به SQL Server نیاز دارد: SQLite نویسنده‌ی هم‌زمان ندارد، پس نتیجه هر چیزی جز «دقیقاً یک موفق» باشد گمراه‌کننده است
    [Fact(Skip = "نیازمند SQL Server است: SQLite قفل نویسنده‌ی هم‌زمان ندارد و نتیجه‌ی تست بی‌معنا می‌شود")]
    public Task Two_simultaneous_bookings_for_one_slot_succeed_exactly_once() => Task.CompletedTask;

    // رگرسیون C3: پرداخت ترکیبی نباید پیش از تأیید درگاه رزرو را Confirmed کند
    [Fact]
    public async Task Mixed_payment_keeps_booking_unconfirmed_until_gateway_is_verified()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var localDate = FutureLocalDate();
        var seed = Seed.Club(db, localDate);
        var start = Seed.SlotStartUtc(localDate, 21);

        var create = await fixture.Bookings(db).CreateAsync(seed.PlayerAProfileId, Dto(seed.CourtId, start), CancellationToken.None);
        Assert.True(create.Ok, $"unexpected failure: {create.Status} {create.Code}");

        var userId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerAProfileId).Select(p => p.UserId).SingleAsync();
        var wallet = new Wallet { UserId = userId, Balance = 0m, RowVersion = new byte[8], CreatedAt = DateTime.UtcNow };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();
        var wallets = new WalletService(db);
        wallets.Credit(wallet, 500_000m, LedgerEntryType.TopUp, "Test", null, "test:mixed:wallet", "seed");
        await db.SaveChangesAsync();

        await using var payDb = fixture.Create();
        var pay = await fixture.Bookings(payDb).PayAsync(userId, seed.PlayerAProfileId, create.Value!,
            new PayDto { Method = PaymentMethod.Mixed, Amount = 1_000_000m, WalletAmount = 500_000m }, CancellationToken.None);
        Assert.True(pay.Ok, $"unexpected failure: {pay.Status} {pay.Code}");
        Assert.Equal("RedirectToGateway", pay.Value!.Status);
        Assert.Equal(500_000m, pay.Value.PaidNow);
        Assert.Equal(500_000m, pay.Value.RemainingForGateway);

        await using (var check = fixture.Create())
        {
            var booking = await check.CourtBookings.Include(b => b.Participants).SingleAsync(b => b.Id == create.Value);
            Assert.Equal(CourtBookingStatus.PendingPayment, booking.Status);
            var participant = booking.Participants.Single(p => p.PlayerProfileId == seed.PlayerAProfileId);
            Assert.Equal(BookingParticipantStatus.PartiallyPaid, participant.Status);
            Assert.Equal(1, await check.Payments.CountAsync(p => p.Status == PaymentStatus.Pending));
        }

        await using (var verify = fixture.Create())
        {
            var payment = await verify.Payments.SingleAsync(p => p.Status == PaymentStatus.Pending);
            await fixture.Bookings(verify).OnBookingPaymentVerifiedAsync(payment, "REF-MIXED", CancellationToken.None);
            await verify.SaveChangesAsync();
        }

        await using var final = fixture.Create();
        var confirmed = await final.CourtBookings.Include(b => b.Participants).SingleAsync(b => b.Id == create.Value);
        Assert.Equal(CourtBookingStatus.Confirmed, confirmed.Status);
        Assert.Equal(BookingParticipantStatus.Paid, confirmed.Participants.Single(p => p.PlayerProfileId == seed.PlayerAProfileId).Status);
    }

    // رگرسیون M3: لغو رزرو مچ باید MatchId را پاک کند تا لینک قدیمی مانع رزرو مجدد نشود
    [Fact]
    public async Task Cancelled_match_booking_clears_match_link_and_allows_rebooking()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var localDate = FutureLocalDate();
        var seed = Seed.Club(db, localDate);
        var start = Seed.SlotStartUtc(localDate, 22);

        var match = new Match
        {
            CreatorPlayerProfileId = seed.PlayerAProfileId,
            Title = "M3 Match",
            Status = MatchStatus.Recruiting,
            Visibility = MatchVisibility.Public,
            JoinMode = MatchJoinMode.Automatic,
            UnfilledPolicy = MatchUnfilledPolicy.Continue,
            CostSplitType = MatchCostSplitType.CreatorPays,
            TotalCost = 1_000_000m,
            MinPlayers = 2,
            MaxPlayers = 4,
            RequiredPlayersCount = 1
        };
        db.Matches.Add(match);
        await db.SaveChangesAsync();

        var matchDto = new BookingCreateDto
        {
            CourtId = seed.CourtId, StartTime = start, PaymentMode = BookingPaymentMode.FullPayment, MatchId = match.Id
        };
        var create = await fixture.Bookings(db).CreateAsync(seed.PlayerAProfileId, matchDto, CancellationToken.None);
        Assert.True(create.Ok, $"unexpected failure: {create.Status} {create.Code}");

        var userId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerAProfileId).Select(p => p.UserId).SingleAsync();
        await using (var cancelDb = fixture.Create())
        {
            var cancel = await fixture.Bookings(cancelDb).CancelAsync(create.Value!, userId, seed.PlayerAProfileId, CancelActor.Booker, CancellationToken.None);
            Assert.True(cancel.Ok, $"unexpected failure: {cancel.Status} {cancel.Code}");
        }

        await using (var verify = fixture.Create())
        {
            var cancelled = await verify.CourtBookings.SingleAsync(b => b.Id == create.Value);
            Assert.Equal(CourtBookingStatus.CancelledByUser, cancelled.Status);
            Assert.Null(cancelled.MatchId);
            var savedMatch = await verify.Matches.SingleAsync(m => m.Id == match.Id);
            Assert.Null(await verify.CourtBookings.FirstOrDefaultAsync(b => b.MatchId == match.Id));
            // لغو رزرو خود مچ را هم لغو می‌کند؛ مچ را دوباره فعال می‌کنیم تا عدم تداخل لینک قدیمی آزمون شود
            savedMatch.Status = MatchStatus.Recruiting;
            await verify.SaveChangesAsync();
        }

        await using var rebookDb = fixture.Create();
        var rebook = await fixture.Bookings(rebookDb).CreateAsync(seed.PlayerAProfileId, matchDto, CancellationToken.None);
        Assert.True(rebook.Ok, $"unexpected failure: {rebook.Status} {rebook.Code}");
        var rebooked = await rebookDb.CourtBookings.SingleAsync(b => b.Id == rebook.Value);
        Assert.Equal(match.Id, rebooked.MatchId);
    }

    // رگرسیون M4: نباید برای یک شرکت‌کننده هم‌زمان دو پرداخت Pending درگاه ساخته شود
    [Fact]
    public async Task Duplicate_pending_gateway_payment_is_rejected()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var localDate = FutureLocalDate();
        var seed = Seed.Club(db, localDate);
        var start = Seed.SlotStartUtc(localDate, 18);

        var create = await fixture.Bookings(db).CreateAsync(seed.PlayerAProfileId, Dto(seed.CourtId, start), CancellationToken.None);
        Assert.True(create.Ok, $"unexpected failure: {create.Status} {create.Code}");
        var userId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerAProfileId).Select(p => p.UserId).SingleAsync();

        await using (var payDb = fixture.Create())
        {
            var first = await fixture.Bookings(payDb).PayAsync(userId, seed.PlayerAProfileId, create.Value!,
                new PayDto { Method = PaymentMethod.Gateway, Amount = 1_000_000m }, CancellationToken.None);
            Assert.True(first.Ok, $"unexpected failure: {first.Status} {first.Code}");
            Assert.Equal("RedirectToGateway", first.Value!.Status);
        }

        await using (var secondDb = fixture.Create())
        {
            var second = await fixture.Bookings(secondDb).PayAsync(userId, seed.PlayerAProfileId, create.Value!,
                new PayDto { Method = PaymentMethod.Gateway, Amount = 1_000_000m }, CancellationToken.None);
            Assert.False(second.Ok);
            Assert.Equal(409, second.Status);
            Assert.Equal("PAYMENT_IN_PROGRESS", second.Code);
        }

        await using var verify = fixture.Create();
        Assert.Equal(1, await verify.Payments.CountAsync(p => p.Status == PaymentStatus.Pending));
        Assert.Equal(1, await verify.Payments.CountAsync());
    }

    // رگرسیون M4: اضافه‌پرداخت پس از تأیید درگاه باید یک‌بار به کیف پول برگردد
    [Fact]
    public async Task Verified_overpayment_is_credited_to_wallet_once()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var localDate = FutureLocalDate();
        var seed = Seed.Club(db, localDate);
        var start = Seed.SlotStartUtc(localDate, 19);

        var create = await fixture.Bookings(db).CreateAsync(seed.PlayerAProfileId, Dto(seed.CourtId, start), CancellationToken.None);
        Assert.True(create.Ok, $"unexpected failure: {create.Status} {create.Code}");

        var booking = await db.CourtBookings.Include(b => b.Participants).SingleAsync(b => b.Id == create.Value);
        var participant = booking.Participants.Single(p => p.PlayerProfileId == seed.PlayerAProfileId);
        var userId = await db.PlayerProfiles.Where(p => p.Id == seed.PlayerAProfileId).Select(p => p.UserId).SingleAsync();

        var staleOld = new Payment
        {
            BookingParticipantId = participant.Id, Amount = 1_000_000m, Gateway = "fake", Authority = "AUTH-OLD",
            TrackingCode = "TRK-OLD", Status = PaymentStatus.Pending,
            CreatedAt = DateTime.UtcNow.AddMinutes(-BookingService.PendingPaymentActiveMinutes - 5)
        };
        var walletSeed = new Wallet { UserId = userId, Balance = 0m, RowVersion = new byte[8], CreatedAt = DateTime.UtcNow };
        db.Wallets.Add(walletSeed);
        db.Payments.Add(staleOld);
        await db.SaveChangesAsync();

        await using (var payDb = fixture.Create())
        {
            var pay = await fixture.Bookings(payDb).PayAsync(userId, seed.PlayerAProfileId, create.Value!,
                new PayDto { Method = PaymentMethod.Gateway, Amount = 1_000_000m }, CancellationToken.None);
            Assert.True(pay.Ok, $"unexpected failure: {pay.Status} {pay.Code}");
            Assert.Equal("RedirectToGateway", pay.Value!.Status);
        }

        int newPaymentId;
        await using (var verifyDb = fixture.Create())
        {
            var pending = await verifyDb.Payments.Where(p => p.Status == PaymentStatus.Pending).OrderBy(p => p.Id).ToListAsync();
            Assert.Equal(2, pending.Count);
            var oldPayment = pending.Single(p => p.Authority == "AUTH-OLD");
            var newPayment = pending.Single(p => p.Authority != "AUTH-OLD");
            newPaymentId = newPayment.Id;

            await fixture.Bookings(verifyDb).OnBookingPaymentVerifiedAsync(oldPayment, "REF-OLD", CancellationToken.None);
            await verifyDb.SaveChangesAsync();
            await fixture.Bookings(verifyDb).OnBookingPaymentVerifiedAsync(newPayment, "REF-NEW", CancellationToken.None);
            await verifyDb.SaveChangesAsync();
            await fixture.Bookings(verifyDb).OnBookingPaymentVerifiedAsync(newPayment, "REF-NEW", CancellationToken.None);
            await verifyDb.SaveChangesAsync();
        }

        await using var check = fixture.Create();
        var wallet = await check.Wallets.SingleAsync(w => w.UserId == userId);
        Assert.Equal(1_000_000m, wallet.Balance);
        Assert.Equal(1, await check.LedgerEntries.CountAsync(l => l.IdempotencyKey == $"refund:overpayment:payment:{newPaymentId}"));
        var confirmed = await check.CourtBookings.SingleAsync(b => b.Id == create.Value);
        Assert.Equal(CourtBookingStatus.Confirmed, confirmed.Status);
    }
}
