using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Services;

public class BookingQueryService
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _timeProvider;

    public BookingQueryService(AppDbContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public Task<BookingDto?> GetAsync(int id, CancellationToken ct)
        => Project(_db.CourtBookings.AsNoTracking().Where(b => b.Id == id)).FirstOrDefaultAsync(ct);

    public Task<bool> IsBookerAsync(int bookingId, int profileId, CancellationToken ct)
        => _db.CourtBookings.AnyAsync(b => b.Id == bookingId && b.BookerPlayerProfileId == profileId, ct);

    // رزروهای کاربر با صفحه‌بندی؛ page از ۱ و pageSize سقف ۵۰ (B8)
    public async Task<PagedResult<BookingDto>> MineAsync(int profileId, int page, int pageSize,
        CourtBookingStatus? status, CancellationToken ct, int? sportId = null)
    {
        var (p, size) = Paging.Normalize(page, pageSize, maxSize: 50);
        var query = _db.CourtBookings.AsNoTracking().Where(b => b.BookerPlayerProfileId == profileId);
        if (status is { } s) query = query.Where(b => b.Status == s);
        if (sportId.HasValue) query = query.Where(b => b.CourtTimeSlot.Court.SportId == sportId);


        var total = await query.CountAsync(ct);
        var items = await Project(query
                .OrderByDescending(b => b.CourtTimeSlot.StartTime)
                .Skip((p - 1) * size).Take(size))
            .ToListAsync(ct);
        return new PagedResult<BookingDto>(items, total, p, size);
    }

    public async Task<List<BookingDto>> ClubBookingsAsync(int clubId, DateTime? from, DateTime? to,
        CourtBookingStatus? status, CancellationToken ct)
    {
        var fromDateOnly = from is { } f && SlotService.IsDateOnly(f);
        var toDateOnly = to is { } t && SlotService.IsDateOnly(t);

        DateTime? fromUtc = null;
        DateTime? toUtc = null;

        if (fromDateOnly || toDateOnly)
        {
            var timezoneId = await _db.ClubSettings.AsNoTracking()
                .Where(s => s.ClubId == clubId)
                .Select(s => s.Timezone)
                .FirstOrDefaultAsync(ct);
            var tz = SlotService.ResolveTimeZone(timezoneId);

            if (from is { } fromValue)
                fromUtc = fromDateOnly ? SlotService.StartOfLocalDayUtc(fromValue, tz) : SlotService.ToUtc(fromValue);
            if (to is { } toValue)
                toUtc = toDateOnly ? SlotService.EndOfLocalDayExclusiveUtc(toValue, tz) : SlotService.ToUtc(toValue);
        }
        else
        {
            if (from is { } fromValue) fromUtc = SlotService.ToUtc(fromValue);
            if (to is { } toValue) toUtc = SlotService.ToUtc(toValue);
        }

        return await ClubBookingsQuery(clubId, fromUtc, toUtc, status).ToListAsync(ct);
    }

    public IQueryable<BookingDto> ClubBookingsQuery(int clubId, DateTime? fromUtc, DateTime? toUtc,
        CourtBookingStatus? status)
    {
        var query = _db.CourtBookings.AsNoTracking().Where(b => b.CourtTimeSlot.Court.ClubId == clubId);
        if (fromUtc is DateTime fu) query = query.Where(b => b.CourtTimeSlot.StartTime >= fu);
        if (toUtc is DateTime tu) query = query.Where(b => b.CourtTimeSlot.StartTime < tu);
        if (status is CourtBookingStatus s) query = query.Where(b => b.Status == s);
        return Project(query.OrderBy(b => b.CourtTimeSlot.StartTime).Take(500));
    }

    public Task<int?> GetClubIdAsync(int bookingId, CancellationToken ct)
        => _db.CourtBookings.Where(b => b.Id == bookingId)
            .Select(b => (int?)b.CourtTimeSlot.Court.ClubId).FirstOrDefaultAsync(ct);

    public async Task<bool> CanManageClubAsync(int clubId, int userId, bool isAdmin, CancellationToken ct)
    {
        if (isAdmin) return true;
        return await _db.Clubs.AnyAsync(c => c.Id == clubId && c.RentalOwnerProfile.UserId == userId, ct)
               || await _db.ClubStaffs.AnyAsync(s => s.ClubId == clubId && s.UserId == userId && s.IsActive, ct);
    }

    public async Task<ServiceResult<bool>> CheckInAsync(int bookingId, int userId, bool isAdmin, CancellationToken ct)
    {
        var booking = await _db.CourtBookings.Include(b => b.CourtTimeSlot)
            .FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null) return ServiceResult<bool>.Fail(404, "NOT_FOUND", "");

        var clubId = await _db.Courts.Where(c => c.Id == booking.CourtTimeSlot.CourtId)
            .Select(c => c.ClubId).FirstAsync(ct);
        if (!await CanManageClubAsync(clubId, userId, isAdmin, ct))
            return ServiceResult<bool>.Fail(403, "FORBIDDEN", "به این باشگاه دسترسی ندارید");
        if (booking.Status != CourtBookingStatus.Confirmed)
            return ServiceResult<bool>.Fail(409, "INVALID_STATE", "فقط رزرو تأییدشده قابل چک‌این است");

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (now < booking.CourtTimeSlot.StartTime.AddMinutes(-30) || now > booking.CourtTimeSlot.EndTime)
            return ServiceResult<bool>.Fail(409, "OUT_OF_WINDOW", "خارج از بازه مجاز چک‌این");

        booking.Status = CourtBookingStatus.CheckedIn;
        _db.BookingCheckIns.Add(new BookingCheckIn
        {
            CourtBookingId = bookingId, Method = CheckInMethod.Manual, CheckedInByUserId = userId, CheckedInAt = now
        });
        _db.BookingStatusHistories.Add(new BookingStatusHistory
        {
            CourtBookingId = bookingId, FromStatus = CourtBookingStatus.Confirmed, ToStatus = CourtBookingStatus.CheckedIn,
            ChangedByUserId = userId, CreatedAt = now
        });
        await _db.SaveChangesAsync(ct);
        return ServiceResult<bool>.Success(true);
    }

    private IQueryable<BookingDto> Project(IQueryable<CourtBooking> query)
        => query.Select(b => new BookingDto(b.Id, b.CourtTimeSlot.CourtId, b.CourtTimeSlot.Court.Name,
            b.CourtTimeSlot.Court.ClubId, b.CourtTimeSlot.Court.Club.Name, b.CourtTimeSlot.StartTime, b.CourtTimeSlot.EndTime,
            b.PaymentMode, b.Status, b.TotalPrice, b.MinimumRequiredPayment,
            _db.Payments.Where(p => p.BookingParticipant.CourtBookingId == b.Id
                                   && p.BookingParticipant.PlayerProfileId == b.BookerPlayerProfileId
                                   && p.Status == PaymentStatus.Successful)
                .Sum(p => (decimal?)p.Amount) ?? 0m,
            b.HoldExpiresAt, b.ConfirmedAt, b.MatchId,
            b.BookerPlayerProfile.User.Name + " " + b.BookerPlayerProfile.User.LastName,
            _db.BookingExtras.Where(x => x.CourtBookingId == b.Id)
                .Select(x => new BookingExtraDto(x.Extra.Name, x.Quantity, x.TotalPrice)).ToList()));
}
