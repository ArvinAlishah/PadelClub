using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

// رگرسیون رفع باگ: زمان محلی تهران با زمان UTC اشتباه گرفته نشود
public class TimezoneTests
{
    [Theory]
    [InlineData(0, 20, 30)]     // ۰۰:۰۰ تهران = ۲۰:۳۰ روز قبل UTC
    [InlineData(9, 5, 30)]      // ۰۹:۰۰ تهران = ۰۵:۳۰ UTC
    [InlineData(18, 14, 30)]    // ۱۸:۰۰ تهران = ۱۴:۳۰ UTC
    [InlineData(23, 19, 30)]
    public void Tehran_local_time_is_converted_to_utc(int tehranHour, int expectedUtcHour, int expectedUtcMinute)
    {
        var local = new DateTime(2026, 7, 1, tehranHour, 0, 0, DateTimeKind.Unspecified);

        var ok = SlotService.TryTehranLocalToUtc(local, out var utc);

        Assert.True(ok);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        var expectedDate = tehranHour == 0 ? new DateTime(2026, 6, 30) : new DateTime(2026, 7, 1);
        Assert.Equal(expectedDate.AddHours(expectedUtcHour).AddMinutes(expectedUtcMinute), utc);
    }

    [Fact]
    public async Task Booking_sent_as_naive_tehran_time_lands_on_the_tehran_slot()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var localDate = DateTime.UtcNow.AddDays(7).Date;
        var seed = Seed.Club(db, localDate);
        var naiveLocal = new DateTime(localDate.Year, localDate.Month, localDate.Day, 18, 0, 0, DateTimeKind.Unspecified);

        var result = await fixture.Bookings(db).CreateAsync(seed.PlayerAProfileId,
            new BookingCreateDto { CourtId = seed.CourtId, StartTime = naiveLocal, PaymentMode = BookingPaymentMode.FullPayment },
            CancellationToken.None);

        Assert.True(result.Ok, $"unexpected failure: {result.Status} {result.Code}");
        await using var verify = fixture.Create();
        var slot = await verify.CourtTimeSlots.SingleAsync();
        Assert.Equal(Seed.SlotStartUtc(localDate, 18), slot.StartTime);
        Assert.Equal(new DateTime(localDate.Year, localDate.Month, localDate.Day, 14, 30, 0), slot.StartTime);
    }

    [Fact]
    public async Task Booking_sent_as_utc_still_works_unchanged()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var localDate = DateTime.UtcNow.AddDays(7).Date;
        var seed = Seed.Club(db, localDate);
        var startUtc = Seed.SlotStartUtc(localDate, 18);

        var result = await fixture.Bookings(db).CreateAsync(seed.PlayerAProfileId,
            new BookingCreateDto { CourtId = seed.CourtId, StartTime = startUtc, PaymentMode = BookingPaymentMode.FullPayment },
            CancellationToken.None);

        Assert.True(result.Ok, $"unexpected failure: {result.Status} {result.Code}");
    }

    [Fact]
    public async Task Naive_time_that_is_not_a_slot_is_rejected_not_shifted()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var localDate = DateTime.UtcNow.AddDays(7).Date;
        var seed = Seed.Club(db, localDate);
        var oddMinute = new DateTime(localDate.Year, localDate.Month, localDate.Day, 18, 17, 0, DateTimeKind.Unspecified);

        var result = await fixture.Bookings(db).CreateAsync(seed.PlayerAProfileId,
            new BookingCreateDto { CourtId = seed.CourtId, StartTime = oddMinute, PaymentMode = BookingPaymentMode.FullPayment },
            CancellationToken.None);

        Assert.Equal(409, result.Status);
        Assert.Equal("SLOT_UNAVAILABLE", result.Code);
    }

    [Fact]
    public async Task Dst_day_with_a_missing_hour_does_not_throw()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var dstDay = new DateTime(2026, 3, 29);   // در Europe/Berlin ساعت ۰۲:۰۰ به ۰۳:۰۰ می‌رود
        var seed = Seed.Club(db, dstDay, "Europe/Berlin");

        var slotService = new SlotService(db);
        var (settings, tz) = await slotService.GetTimingAsync(seed.ClubId, CancellationToken.None);
        var courtInfo = new CourtInfo(seed.CourtId, seed.ClubId, "C", 100m, 0m);

        var slots = await slotService.GetSlotsAsync(courtInfo, settings, tz, dstDay, CancellationToken.None);

        Assert.DoesNotContain(slots, s => TimeZoneInfo.ConvertTimeFromUtc(s.StartTime, tz).Hour == 2);
        Assert.Contains(slots, s => TimeZoneInfo.ConvertTimeFromUtc(s.StartTime, tz).Hour == 3);
    }

    [Fact]
    public void Withdrawal_quota_uses_the_tehran_calendar_day()
    {
        var tz = SlotService.IranTimeZone;

        // ۲۳:۵۹ تهران ۳۰ نوامبر
        var lateNight = new DateTime(2026, 11, 30, 20, 29, 0, DateTimeKind.Utc);
        var (startLate, endLate) = SlotService.LocalDayBoundsUtc(lateNight, tz);

        // ۰۰:۰۱ تهران ۱ دسامبر
        var justAfterMidnight = new DateTime(2026, 11, 30, 20, 31, 0, DateTimeKind.Utc);
        var (startNew, endNew) = SlotService.LocalDayBoundsUtc(justAfterMidnight, tz);

        Assert.NotEqual(startLate, startNew);
        Assert.Equal(new DateTime(2026, 11, 29, 20, 30, 0, DateTimeKind.Utc), startLate);
        Assert.Equal(new DateTime(2026, 11, 30, 20, 30, 0, DateTimeKind.Utc), startNew);
        Assert.Equal(startNew, endLate);
        Assert.Equal(TimeSpan.FromHours(24), endNew - startNew);
    }

    [Fact]
    public void Midnight_utc_is_not_midnight_in_tehran()
    {
        var tz = SlotService.IranTimeZone;
        var (start, end) = SlotService.LocalDayBoundsUtc(new DateTime(2026, 12, 1, 0, 30, 0, DateTimeKind.Utc), tz);

        // ۰۰:۳۰ UTC = ۰۴:۰۰ تهران، یعنی همان روز محلی ۱ دسامبر
        Assert.Equal(new DateTime(2026, 11, 30, 20, 30, 0, DateTimeKind.Utc), start);
        Assert.True(end > start);
        Assert.Equal(TimeSpan.FromHours(24), end - start);
    }

    [Fact]
    public async Task Club_bookings_date_only_range_includes_the_entire_selected_local_day()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var localDate = new DateTime(2026, 12, 29);
        var seed = Seed.Club(db, localDate);

        var beforeStart = await AddBooking(db, seed, Seed.SlotStartUtc(localDate.AddDays(-1), 23).AddMinutes(30));
        var earlyOnStartDay = await AddBooking(db, seed, Seed.SlotStartUtc(localDate, 0).AddMinutes(30));
        var lateOnEndDay = await AddBooking(db, seed, Seed.SlotStartUtc(localDate.AddDays(1), 23));
        var afterEnd = await AddBooking(db, seed, Seed.SlotStartUtc(localDate.AddDays(2), 0).AddMinutes(30));

        var service = new BookingQueryService(db, TimeProvider.System);
        var result = await service.ClubBookingsAsync(seed.ClubId, localDate, localDate.AddDays(1),
            null, CancellationToken.None);

        Assert.Equal(new[] { earlyOnStartDay, lateOnEndDay }, result.Select(b => b.Id).OrderBy(id => id));
        Assert.DoesNotContain(result, b => b.Id == beforeStart || b.Id == afterEnd);
    }

    [Fact]
    public async Task Club_bookings_date_only_range_uses_the_club_timezone()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var localDate = new DateTime(2026, 12, 29);
        var seed = Seed.Club(db, localDate, "Europe/Berlin");
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

        var earlyBooking = await AddBooking(db, seed,
            TimeZoneInfo.ConvertTimeToUtc(localDate.AddMinutes(30), tz));
        var lateBooking = await AddBooking(db, seed,
            TimeZoneInfo.ConvertTimeToUtc(localDate.AddHours(23).AddMinutes(30), tz));

        var service = new BookingQueryService(db, TimeProvider.System);
        var result = await service.ClubBookingsAsync(seed.ClubId, localDate, localDate,
            null, CancellationToken.None);

        Assert.Equal(new[] { earlyBooking, lateBooking }, result.Select(b => b.Id).OrderBy(id => id));
    }

    [Fact]
    public void Club_bookings_query_translates_on_sql_server()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(new FakeDbConnection())
            .Options;
        using var db = new AppDbContext(options);
        var service = new BookingQueryService(db, TimeProvider.System);

        var sql = service.ClubBookingsQuery(1,
            new DateTime(2026, 12, 28, 20, 30, 0, DateTimeKind.Utc),
            new DateTime(2027, 1, 4, 20, 30, 0, DateTimeKind.Utc),
            CourtBookingStatus.Confirmed).ToQueryString();

        Assert.Contains("SELECT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY", sql, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<int> AddBooking(TestAppDbContext db, ClubFixture seed, DateTime startUtc)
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
}
