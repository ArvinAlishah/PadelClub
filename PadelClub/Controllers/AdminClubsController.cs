using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/admin/clubs")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminClubsController : ApiControllerBase
{
    private readonly TimeProvider _time;

    public AdminClubsController(AppDbContext db, TimeProvider? time = null) : base(db)
        => _time = time ?? TimeProvider.System;

    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminClubRowDto>>> List(
        [FromQuery] int? status = null,
        [FromQuery] string? q = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = Db.Clubs.AsNoTracking();
        if (status is not null) query = query.Where(c => (int)c.Status == status);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(c => c.Name.Contains(term) || c.City.Name.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(c => c.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(c => new
            {
                c.Id,
                c.Name,
                CityName = c.City.Name,
                c.Status,
                c.IsActive,
                CourtsCount = c.Courts.Count(x => x.IsActive),
                OwnerFirstName = c.RentalOwnerProfile.User.Name,
                OwnerLastName = c.RentalOwnerProfile.User.LastName
            })
            .ToListAsync(ct);

        var items = rows.Select(c => new AdminClubRowDto(
            c.Id, c.Name, c.CityName, (int)c.Status, c.IsActive, c.CourtsCount,
            $"{c.OwnerFirstName} {c.OwnerLastName}".Trim())).ToList();

        return new PagedResult<AdminClubRowDto>(items, total, p, size);
    }

    [HttpGet("{clubId:int}/courts")]
    public async Task<ActionResult<List<AdminCourtRowDto>>> Courts(int clubId, CancellationToken ct)
    {
        var club = await Db.Clubs.AsNoTracking()
            .Where(c => c.Id == clubId)
            .Select(c => new { c.Id, c.Name, CityName = c.City.Name })
            .FirstOrDefaultAsync(ct);
        if (club is null) return Error(404, "CLUB_NOT_FOUND", "باشگاه پیدا نشد");

        var now = _time.GetUtcNow().UtcDateTime;
        return await Db.Courts.AsNoTracking()
            .Where(c => c.ClubId == clubId)
            .OrderBy(c => c.Id)
            .Select(c => new AdminCourtRowDto(c.Id, c.ClubId, club.Name, club.CityName, c.Name,
                c.SportId, c.Sport.Name, c.IsIndoor, c.HourlyRate, c.MinimumBookingPayment, c.IsActive,
                Db.CourtBookings.Count(b => b.CourtTimeSlot.CourtId == c.Id && b.CourtTimeSlot.StartTime > now &&
                    (b.Status == CourtBookingStatus.PendingPayment || b.Status == CourtBookingStatus.Confirmed))))
            .ToListAsync(ct);
    }

    [HttpPost("{clubId:int}/courts")]
    public async Task<ActionResult<AdminCourtRowDto>> CreateCourt(int clubId, CourtUpsertDto dto, CancellationToken ct)
    {
        var club = await Db.Clubs.AsNoTracking()
            .Where(c => c.Id == clubId)
            .Select(c => new { c.Id, c.Name, CityName = c.City.Name, c.IsActive, c.Status })
            .FirstOrDefaultAsync(ct);
        if (club is null) return Error(404, "CLUB_NOT_FOUND", "باشگاه پیدا نشد");
        if (!club.IsActive || club.Status == ClubStatus.Archived)
            return Error(409, "CLUB_ARCHIVED", "باشگاه بایگانی‌شده قابل ویرایش نیست");

        var invalid = await CourtValidation.ValidateAsync(Db, clubId, dto, null, ct);
        if (invalid is not null) return Error(invalid.Status, invalid.Code, invalid.Message);

        var sportName = await Db.Sports.Where(s => s.Id == dto.SportId).Select(s => s.Name).FirstAsync(ct);
        var court = new Court { ClubId = clubId };
        CourtValidation.Apply(court, dto);
        Db.Courts.Add(court);
        await Db.SaveChangesAsync(ct);
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "court.create", "Court", court.Id.ToString(), null,
            AuditLogFactory.Json(new
            {
                court.ClubId, court.Name, court.SportId, court.IsIndoor,
                court.HourlyRate, court.MinimumBookingPayment, court.IsActive
            }),
            HttpContext, _time));
        await Db.SaveChangesAsync(ct);

        var row = new AdminCourtRowDto(court.Id, clubId, club.Name, club.CityName, court.Name,
            court.SportId, sportName, court.IsIndoor, court.HourlyRate, court.MinimumBookingPayment, court.IsActive, 0);
        return Created($"/api/admin/courts/{court.Id}", row);
    }
}

[Route("api/admin/courts")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminCourtsController : ApiControllerBase
{
    private readonly TimeProvider _time;

    public AdminCourtsController(AppDbContext db, TimeProvider time) : base(db) => _time = time;

    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminCourtRowDto>>> List(
        [FromQuery] int? clubId = null,
        [FromQuery] int? sportId = null,
        [FromQuery] string? q = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = Db.Courts.AsNoTracking().AsQueryable();
        if (clubId is int cid) query = query.Where(c => c.ClubId == cid);
        if (sportId is int sid) query = query.Where(c => c.SportId == sid);
        if (isActive is bool active) query = query.Where(c => c.IsActive == active);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(c => c.Name.Contains(term) || c.Club.Name.Contains(term) || c.Club.City.Name.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var now = _time.GetUtcNow().UtcDateTime;
        var items = await query
            .OrderBy(c => c.Club.Name).ThenBy(c => c.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(c => new AdminCourtRowDto(c.Id, c.ClubId, c.Club.Name, c.Club.City.Name, c.Name,
                c.SportId, c.Sport.Name, c.IsIndoor, c.HourlyRate, c.MinimumBookingPayment, c.IsActive,
                Db.CourtBookings.Count(b => b.CourtTimeSlot.CourtId == c.Id && b.CourtTimeSlot.StartTime > now &&
                    (b.Status == CourtBookingStatus.PendingPayment || b.Status == CourtBookingStatus.Confirmed))))
            .ToListAsync(ct);
        return new PagedResult<AdminCourtRowDto>(items, total, p, size);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, CourtUpsertDto dto, CancellationToken ct)
    {
        var court = await Db.Courts.Include(c => c.Images).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (court is null) return Error(404, "COURT_NOT_FOUND", "زمین پیدا نشد");

        var invalid = await CourtValidation.ValidateAsync(Db, court.ClubId, dto, id, ct);
        if (invalid is not null) return Error(invalid.Status, invalid.Code, invalid.Message);

        var old = new
        {
            court.Name, court.SportId, court.IsIndoor,
            court.HourlyRate, court.MinimumBookingPayment, court.IsActive
        };
        CourtValidation.Apply(court, dto);
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "court.update", "Court", id.ToString(),
            AuditLogFactory.Json(old),
            AuditLogFactory.Json(new
            {
                court.Name, court.SportId, court.IsIndoor,
                court.HourlyRate, court.MinimumBookingPayment, court.IsActive
            }),
            HttpContext, _time));
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/activate")]
    public Task<IActionResult> Activate(int id, ReasonDto? dto, CancellationToken ct)
        => SetActiveAsync(id, true, dto, ct);

    [HttpPost("{id:int}/deactivate")]
    public Task<IActionResult> Deactivate(int id, ReasonDto? dto, CancellationToken ct)
        => SetActiveAsync(id, false, dto, ct);

    private async Task<IActionResult> SetActiveAsync(int id, bool active, ReasonDto? dto, CancellationToken ct)
    {
        var reason = dto?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return Error(400, "REASON_REQUIRED", "دلیل این اقدام را وارد کنید");
        if (reason.Length > 1000) return Error(400, "VALIDATION_ERROR", "دلیل بیش از حد طولانی است");

        var court = await Db.Courts.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (court is null) return Error(404, "COURT_NOT_FOUND", "زمین پیدا نشد");
        if (court.IsActive == active)
            return Error(409, "INVALID_STATE", active ? "این زمین فعال است" : "این زمین غیرفعال است");

        if (!active)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            var hasFuture = await Db.CourtBookings.AnyAsync(b =>
                b.CourtTimeSlot.CourtId == id && b.CourtTimeSlot.StartTime > now &&
                (b.Status == CourtBookingStatus.PendingPayment || b.Status == CourtBookingStatus.Confirmed), ct);
            if (hasFuture)
                return Error(409, "HAS_FUTURE_BOOKINGS", "این زمین رزرو آینده فعال دارد");
        }

        var old = court.IsActive;
        court.IsActive = active;
        Db.AuditLogs.Add(AuditLogFactory.Create(
            CurrentUserId, active ? "court.activate" : "court.deactivate", "Court", id.ToString(),
            AuditLogFactory.Json(new { isActive = old }),
            AuditLogFactory.Json(new { isActive = active, reason }),
            HttpContext, _time));
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }
}

internal static class AuditLogFactory
{
    public static AuditLog Create(
        int userId, string action, string entityType, string? entityId,
        string? oldValuesJson, string? newValuesJson, HttpContext? http, TimeProvider time) => new()
    {
        UserId = userId,
        Action = action,
        EntityType = entityType,
        EntityId = entityId,
        OldValuesJson = oldValuesJson,
        NewValuesJson = newValuesJson,
        IpAddress = http?.Connection.RemoteIpAddress?.ToString(),
        RequestId = http?.TraceIdentifier,
        CreatedAt = time.GetUtcNow().UtcDateTime
    };

    public static string Json(object value) => System.Text.Json.JsonSerializer.Serialize(value);
}
