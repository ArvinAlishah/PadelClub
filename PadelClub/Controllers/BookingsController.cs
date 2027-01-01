using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Enums;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/bookings")]
public class BookingsController : ApiControllerBase
{
    private readonly BookingService _bookings;
    private readonly BookingQueryService _queries;
    private readonly SlotService _slots;

    public BookingsController(AppDbContext db, BookingService bookings, BookingQueryService queries, SlotService slots) : base(db)
    {
        _bookings = bookings; _queries = queries; _slots = slots;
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

        var created = await _queries.GetAsync(result.Value, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Value }, created);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<BookingDto>> Get(int id, CancellationToken ct)
    {
        var dto = await _queries.GetAsync(id, ct);
        if (dto is null) return NotFound();

        var me = await GetOrCreateMyProfileIdAsync(ct);
        var isBooker = await _queries.IsBookerAsync(id, me, ct);
        if (!isBooker && !IsAdmin
            && !await _queries.CanManageClubAsync(dto.ClubId, CurrentUserId, IsAdmin, ct)) return NotFound();
        return dto;
    }

    [HttpGet("mine")]
    public async Task<ActionResult<PagedResult<BookingDto>>> Mine(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] CourtBookingStatus? status = null, [FromQuery] int? sportId = null, CancellationToken ct = default)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        return Ok(await _queries.MineAsync(me, page, pageSize, status, ct, sportId));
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
    [HttpGet("club/{clubId:int}"), Authorize(Policy = Policies.ClubOperations)]
    public async Task<ActionResult<List<BookingDto>>> ClubBookings(int clubId, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] CourtBookingStatus? status, CancellationToken ct)
    {
        if (!await _queries.CanManageClubAsync(clubId, CurrentUserId, IsAdmin, ct))
            return Error(403, "FORBIDDEN", "به این باشگاه دسترسی ندارید");

        return await _queries.ClubBookingsAsync(clubId, from, to, status, ct);
    }

    // لغو توسط باشگاه: بازپرداخت ۱۰۰٪ و امتیاز منفی برای باشگاه
    [HttpPost("{id:int}/club-cancel"), Authorize(Policy = Policies.ClubOperations)]
    public async Task<IActionResult> ClubCancel(int id, CancellationToken ct)
    {
        var clubId = await _queries.GetClubIdAsync(id, ct);
        if (clubId is null) return NotFound();
        if (!await _queries.CanManageClubAsync(clubId.Value, CurrentUserId, IsAdmin, ct))
            return Error(403, "FORBIDDEN", "به این باشگاه دسترسی ندارید");

        var actor = IsAdmin ? CancelActor.Admin : CancelActor.Club;
        var result = await _bookings.CancelAsync(id, CurrentUserId, null, actor, ct);
        return result.Ok ? Ok(new { refunded = result.Value }) : Error(result.Status, result.Code!, result.Message!);
    }

    // چک‌این دستی توسط باشگاه، از ۳۰ دقیقه قبل تا پایان زمان
    [HttpPost("{id:int}/check-in"), Authorize(Policy = Policies.ClubOperations)]
    public async Task<IActionResult> CheckIn(int id, CancellationToken ct)
    {
        var result = await _queries.CheckInAsync(id, CurrentUserId, IsAdmin, ct);
        if (result.Ok) return NoContent();
        if (result.Status == 404 && result.Code == "NOT_FOUND") return NotFound();
        return Error(result.Status, result.Code!, result.Message!);
    }
}
