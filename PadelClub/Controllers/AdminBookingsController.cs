using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/admin/bookings")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminBookingsController : ApiControllerBase
{
    private readonly BookingService _bookings;
    private readonly TimeProvider _time;

    public AdminBookingsController(AppDbContext db, BookingService bookings, TimeProvider time) : base(db)
    {
        _bookings = bookings;
        _time = time;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminBookingRowDto>>> List(
        [FromQuery] int? status = null,
        [FromQuery] string? q = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = Db.CourtBookings.AsNoTracking();
        if (status is not null) query = query.Where(b => (int)b.Status == status);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(b =>
                b.BookerPlayerProfile.User.Name.Contains(term)
                || b.BookerPlayerProfile.User.LastName.Contains(term)
                || b.BookerPlayerProfile.User.Mobile.Contains(term)
                || b.CourtTimeSlot.Court.Club.Name.Contains(term)
                || b.CourtTimeSlot.Court.Name.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(b => new
            {
                b.Id,
                ClubName = b.CourtTimeSlot.Court.Club.Name,
                CourtName = b.CourtTimeSlot.Court.Name,
                StartTime = b.CourtTimeSlot.StartTime,
                BookerFirstName = b.BookerPlayerProfile.User.Name,
                BookerLastName = b.BookerPlayerProfile.User.LastName,
                BookerMobile = b.BookerPlayerProfile.User.Mobile,
                b.TotalPrice,
                b.Status,
                b.PaymentMode,
                b.CreatedAt
            })
            .ToListAsync(ct);

        var items = rows.Select(b => new AdminBookingRowDto(
            b.Id, b.ClubName, b.CourtName, b.StartTime,
            $"{b.BookerFirstName} {b.BookerLastName}".Trim(), b.BookerMobile,
            b.TotalPrice, (int)b.Status, (int)b.PaymentMode, b.CreatedAt)).ToList();

        return new PagedResult<AdminBookingRowDto>(items, total, p, size);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminBookingDetailDto>> Get(int id, CancellationToken ct)
    {
        var booking = await Db.CourtBookings.AsNoTracking()
            .Where(b => b.Id == id)
            .Select(b => new
            {
                b.Id,
                ClubName = b.CourtTimeSlot.Court.Club.Name,
                CourtName = b.CourtTimeSlot.Court.Name,
                StartTime = b.CourtTimeSlot.StartTime,
                BookerFirstName = b.BookerPlayerProfile.User.Name,
                BookerLastName = b.BookerPlayerProfile.User.LastName,
                BookerMobile = b.BookerPlayerProfile.User.Mobile,
                b.TotalPrice,
                b.Status,
                b.PaymentMode,
                b.CreatedAt,
                b.MinimumRequiredPayment,
                b.HoldExpiresAt,
                b.ConfirmedAt,
                b.MatchId
            })
            .FirstOrDefaultAsync(ct);
        if (booking is null) return Error(404, "BOOKING_NOT_FOUND", "رزرو پیدا نشد");

        var payments = await Db.Payments.AsNoTracking()
            .Where(p => p.BookingParticipant.CourtBookingId == id && p.IsActive)
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Select(p => new AdminPaymentDto(
                p.Id, p.Amount, p.Gateway, p.TrackingCode, (int)p.Status, p.CreatedAt, p.PaidAt))
            .ToListAsync(ct);

        var row = new AdminBookingRowDto(
            booking.Id, booking.ClubName, booking.CourtName, booking.StartTime,
            $"{booking.BookerFirstName} {booking.BookerLastName}".Trim(), booking.BookerMobile,
            booking.TotalPrice, (int)booking.Status, (int)booking.PaymentMode, booking.CreatedAt);

        return new AdminBookingDetailDto(
            row, booking.MinimumRequiredPayment, booking.HoldExpiresAt, booking.ConfirmedAt,
            booking.MatchId, payments);
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, ReasonDto? dto, CancellationToken ct)
    {
        var reason = dto?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return Error(400, "REASON_REQUIRED", "دلیل این اقدام را وارد کنید");
        if (reason.Length > 1000) return Error(400, "VALIDATION_ERROR", "دلیل بیش از حد طولانی است");

        var oldStatus = await Db.CourtBookings.AsNoTracking()
            .Where(b => b.Id == id).Select(b => (int?)b.Status).FirstOrDefaultAsync(ct);
        if (oldStatus is null) return Error(404, "BOOKING_NOT_FOUND", "رزرو پیدا نشد");

        var result = await _bookings.CancelAsync(id, CurrentUserId, null, CancelActor.Admin, ct);
        if (!result.Ok) return Error(result.Status, result.Code!, result.Message!);

        var newStatus = await Db.CourtBookings.AsNoTracking()
            .Where(b => b.Id == id).Select(b => (int?)b.Status).FirstOrDefaultAsync(ct) ?? 0;
        Db.AuditLogs.Add(AuditLogFactory.Create(
            CurrentUserId, "booking.cancel", "CourtBooking", id.ToString(),
            AuditLogFactory.Json(new { status = oldStatus.Value }),
            AuditLogFactory.Json(new { status = newStatus, refunded = result.Value, reason }),
            HttpContext, _time));
        await Db.SaveChangesAsync(ct);

        return Ok(new { refunded = result.Value });
    }
}
