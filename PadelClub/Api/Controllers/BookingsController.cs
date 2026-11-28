using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Api;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using PadelPlatform.Domain.Enums;

namespace PadelClub.Controllers;

public record BookingExtraDto(string Name, int Quantity, decimal TotalPrice);

public record BookingDto(int Id, int CourtId, string CourtName, int ClubId, string ClubName, DateTime StartTime,
    DateTime EndTime, BookingPaymentMode PaymentMode, CourtBookingStatus Status, decimal TotalPrice,
    decimal MinimumRequiredPayment, decimal PaidByBooker, DateTime HoldExpiresAt, DateTime? ConfirmedAt, int? MatchId,
    string BookerName, List<BookingExtraDto> Extras);

[Route("api/bookings")]
public class BookingsController : ApiControllerBase
{
    private readonly BookingService _bookings;
    private readonly SlotService _slots;

    public BookingsController(AppDbContext db, BookingService bookings, SlotService slots) : base(db)
    {
        _bookings = bookings; _slots = slots;
    }

    // ---------- اسلات‌های قابل رزرو یک روز (تاریخ به وقت باشگاه) ----------
    [HttpGet("~/api/courts/{courtId:int}/availability"), AllowAnonymous]
    public async Task<ActionResult<List<SlotDto>>> Availability(int courtId, [FromQuery] DateTime date, CancellationToken ct)
    {
        var court = await _slots.GetBookableCourtAsync(courtId, ct);
        if (court is null) return NotFound();
        var (settings, tz) = await _slots.GetTimingAsync(court.ClubId, ct);
        return await _slots.GetSlotsAsync(court, settings, tz, date.Date, ct);
    }

    // ---------- ساخت Hold ----------
    [HttpPost]
    public async Task<ActionResult<BookingDto>> Create(BookingCreateDto dto, CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _bookings.CreateAsync(profileId, dto, ct);
        if (!result.Ok) return Error(result.Status, result.Code!, result.Message!);

        var created = await LoadAsync(result.Value, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Value }, created);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<BookingDto>> Get(int id, CancellationToken ct)
    {
        var dto = await LoadAsync(id, ct);
        if (dto is null) return NotFound();

        var me = await GetOrCreateMyProfileIdAsync(ct);
        var isBooker = await Db.CourtBookings.AnyAsync(b => b.Id == id && b.BookerPlayerProfileId == me, ct);
        if (!isBooker && !IsAdmin && !await CanManageClubAsync(dto.ClubId, ct)) return NotFound();
        return dto;
    }

    [HttpGet("mine")]
    public async Task<List<BookingDto>> Mine(CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        return await Project(Db.CourtBookings.AsNoTracking().Where(b => b.BookerPlayerProfileId == me))
            .OrderByDescending(b => b.StartTime).Take(100).ToListAsync(ct);
    }

    // ---------- پرداخت ----------
    [HttpPost("{id:int}/pay")]
    public async Task<ActionResult<PayResultDto>> Pay(int id, PayDto dto, CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _bookings.PayAsync(CurrentUserId, profileId, id, dto, ct);
        return result.Ok ? result.Value! : Error(result.Status, result.Code!, result.Message!);
    }

    // ---------- لغو توسط رزروکننده ----------
    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _bookings.CancelAsync(id, CurrentUserId, profileId, CancelActor.Booker, ct);
        return result.Ok ? Ok(new { refunded = result.Value }) : Error(result.Status, result.Code!, result.Message!);
    }

    // ---------- سمت باشگاه ----------
    [HttpGet("club/{clubId:int}"), Authorize(Roles = "ClubOwner,Staff,Admin,SuperAdmin")]
    public async Task<ActionResult<List<BookingDto>>> ClubBookings(int clubId, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] CourtBookingStatus? status, CancellationToken ct)
    {
        if (!await CanManageClubAsync(clubId, ct)) return Error(403, "FORBIDDEN", "به این باشگاه دسترسی ندارید");

        var query = Db.CourtBookings.AsNoTracking().Where(b => b.CourtTimeSlot.Court.ClubId == clubId);
        if (from is DateTime f) { var fu = SlotService.ToUtc(f); query = query.Where(b => b.CourtTimeSlot.StartTime >= fu); }
        if (to is DateTime t) { var tu = SlotService.ToUtc(t); query = query.Where(b => b.CourtTimeSlot.StartTime < tu); }
        if (status is CourtBookingStatus s) query = query.Where(b => b.Status == s);
        return await Project(query).OrderBy(b => b.StartTime).Take(500).ToListAsync(ct);
    }

    // لغو توسط باشگاه: بازپرداخت ۱۰۰٪ و امتیاز منفی برای باشگاه
    [HttpPost("{id:int}/club-cancel"), Authorize(Roles = "ClubOwner,Staff,Admin,SuperAdmin")]
    public async Task<IActionResult> ClubCancel(int id, CancellationToken ct)
    {
        var clubId = await Db.CourtBookings.Where(b => b.Id == id).Select(b => (int?)b.CourtTimeSlot.Court.ClubId).FirstOrDefaultAsync(ct);
        if (clubId is null) return NotFound();
        if (!await CanManageClubAsync(clubId.Value, ct)) return Error(403, "FORBIDDEN", "به این باشگاه دسترسی ندارید");

        var actor = IsAdmin ? CancelActor.Admin : CancelActor.Club;
        var result = await _bookings.CancelAsync(id, CurrentUserId, null, actor, ct);
        return result.Ok ? Ok(new { refunded = result.Value }) : Error(result.Status, result.Code!, result.Message!);
    }

    // چک‌این دستی توسط باشگاه، از ۳۰ دقیقه قبل تا پایان زمان
    [HttpPost("{id:int}/check-in"), Authorize(Roles = "ClubOwner,Staff,Admin,SuperAdmin")]
    public async Task<IActionResult> CheckIn(int id, CancellationToken ct)
    {
        var booking = await Db.CourtBookings.Include(b => b.CourtTimeSlot).FirstOrDefaultAsync(b => b.Id == id, ct);
        if (booking is null) return NotFound();

        var clubId = await Db.Courts.Where(c => c.Id == booking.CourtTimeSlot.CourtId).Select(c => c.ClubId).FirstAsync(ct);
        if (!await CanManageClubAsync(clubId, ct)) return Error(403, "FORBIDDEN", "به این باشگاه دسترسی ندارید");
        if (booking.Status != CourtBookingStatus.Confirmed)
            return Error(409, "INVALID_STATE", "فقط رزرو تأییدشده قابل چک‌این است");

        var now = DateTime.UtcNow;
        if (now < booking.CourtTimeSlot.StartTime.AddMinutes(-30) || now > booking.CourtTimeSlot.EndTime)
            return Error(409, "OUT_OF_WINDOW", "خارج از بازه مجاز چک‌این");

        booking.Status = CourtBookingStatus.CheckedIn;
        Db.BookingCheckIns.Add(new BookingCheckIn
        {
            CourtBookingId = id, Method = CheckInMethod.Manual, CheckedInByUserId = CurrentUserId, CheckedInAt = now
        });
        Db.BookingStatusHistories.Add(new BookingStatusHistory
        {
            CourtBookingId = id, FromStatus = CourtBookingStatus.Confirmed, ToStatus = CourtBookingStatus.CheckedIn,
            ChangedByUserId = CurrentUserId, CreatedAt = now
        });
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- کمکی‌ها ----------
    // مالک، ادمین یا کارمند فعال همان باشگاه
    private async Task<bool> CanManageClubAsync(int clubId, CancellationToken ct)
    {
        if (IsAdmin) return true;
        var uid = CurrentUserId;
        return await Db.Clubs.AnyAsync(c => c.Id == clubId && c.RentalOwnerProfile.UserId == uid, ct)
               || await Db.ClubStaffs.AnyAsync(s => s.ClubId == clubId && s.UserId == uid && s.IsActive, ct);
    }

    private async Task<BookingDto?> LoadAsync(int id, CancellationToken ct)
        => await Project(Db.CourtBookings.AsNoTracking().Where(b => b.Id == id)).FirstOrDefaultAsync(ct);

    private IQueryable<BookingDto> Project(IQueryable<CourtBooking> query)
        => query.Select(b => new BookingDto(b.Id, b.CourtTimeSlot.CourtId, b.CourtTimeSlot.Court.Name,
            b.CourtTimeSlot.Court.ClubId, b.CourtTimeSlot.Court.Club.Name, b.CourtTimeSlot.StartTime, b.CourtTimeSlot.EndTime,
            b.PaymentMode, b.Status, b.TotalPrice, b.MinimumRequiredPayment,
            Db.Payments.Where(p => p.BookingParticipant.CourtBookingId == b.Id
                                   && p.BookingParticipant.PlayerProfileId == b.BookerPlayerProfileId
                                   && p.Status == PaymentStatus.Successful).Sum(p => (decimal?)p.Amount) ?? 0m,
            b.HoldExpiresAt, b.ConfirmedAt, b.MatchId,
            b.BookerPlayerProfile.User.Name + " " + b.BookerPlayerProfile.User.LastName,
            Db.BookingExtras.Where(x => x.CourtBookingId == b.Id)
                .Select(x => new BookingExtraDto(x.Extra.Name, x.Quantity, x.TotalPrice)).ToList()));
}
