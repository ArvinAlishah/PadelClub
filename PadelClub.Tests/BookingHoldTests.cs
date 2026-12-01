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
}
