using Microsoft.EntityFrameworkCore;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

// رگرسیون رفع باگ: تصمیم «اسلات اشغال است» باید Hold معتبر را اشغال و Hold منقضی را آزاد بداند
public class SlotOccupancyTests
{
    private static CourtBooking Booking(int slotId, int profileId, CourtBookingStatus status, DateTime holdExpiresAt)
        => new()
        {
            CourtTimeSlotId = slotId, BookerPlayerProfileId = profileId, TotalPrice = 1_000_000m,
            MinimumRequiredPayment = 500_000m, PaymentMode = BookingPaymentMode.FullPayment,
            Status = status, CreatedAt = DateTime.UtcNow.AddMinutes(-5), HoldExpiresAt = holdExpiresAt
        };

    private static async Task<(int SlotId, int ProfileId)> Arrange(TestAppDbContext db)
    {
        var localDate = DateTime.UtcNow.AddDays(7).Date;
        var seed = Seed.Club(db, localDate);
        var start = Seed.SlotStartUtc(localDate, 18);
        var slot = new CourtTimeSlot
        {
            CourtId = seed.CourtId, StartTime = start, EndTime = start.AddHours(1), Status = CourtSlotStatus.Available
        };
        db.Add(slot);
        await db.SaveChangesAsync();
        return (slot.Id, seed.PlayerAProfileId);
    }

    [Fact]
    public async Task Valid_hold_occupies_the_slot()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var (slotId, profileId) = await Arrange(db);
        db.Add(Booking(slotId, profileId, CourtBookingStatus.PendingPayment, DateTime.UtcNow.AddMinutes(9)));
        await db.SaveChangesAsync();

        Assert.True(await fixture.Bookings(db).SlotIsOccupiedAsync(slotId, DateTime.UtcNow, CancellationToken.None));
    }

    [Theory]
    [InlineData(CourtBookingStatus.Confirmed)]
    [InlineData(CourtBookingStatus.CheckedIn)]
    [InlineData(CourtBookingStatus.Completed)]
    [InlineData(CourtBookingStatus.NoShow)]
    public async Task Paid_bookings_occupy_the_slot(CourtBookingStatus status)
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var (slotId, profileId) = await Arrange(db);
        db.Add(Booking(slotId, profileId, status, DateTime.UtcNow.AddMinutes(-1)));
        await db.SaveChangesAsync();

        Assert.True(await fixture.Bookings(db).SlotIsOccupiedAsync(slotId, DateTime.UtcNow, CancellationToken.None));
    }

    [Theory]
    [InlineData(CourtBookingStatus.Expired)]
    [InlineData(CourtBookingStatus.CancelledByUser)]
    [InlineData(CourtBookingStatus.CancelledByClub)]
    public async Task Dead_bookings_do_not_occupy_the_slot(CourtBookingStatus status)
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var (slotId, profileId) = await Arrange(db);
        db.Add(Booking(slotId, profileId, status, DateTime.UtcNow.AddMinutes(9)));
        await db.SaveChangesAsync();

        Assert.False(await fixture.Bookings(db).SlotIsOccupiedAsync(slotId, DateTime.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task Expired_hold_does_not_occupy_the_slot()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var (slotId, profileId) = await Arrange(db);
        db.Add(Booking(slotId, profileId, CourtBookingStatus.PendingPayment, DateTime.UtcNow.AddMinutes(-1)));
        await db.SaveChangesAsync();

        Assert.False(await fixture.Bookings(db).SlotIsOccupiedAsync(slotId, DateTime.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task Empty_slot_is_free()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var (slotId, _) = await Arrange(db);

        Assert.False(await fixture.Bookings(db).SlotIsOccupiedAsync(slotId, DateTime.UtcNow, CancellationToken.None));
    }
}
