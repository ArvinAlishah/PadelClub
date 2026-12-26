using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Controllers;

[Route("api/admin/clubs")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminClubsController : ApiControllerBase
{
    public AdminClubsController(AppDbContext db) : base(db) { }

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
            .Select(c => new { c.Id, c.Name })
            .FirstOrDefaultAsync(ct);
        if (club is null) return Error(404, "CLUB_NOT_FOUND", "باشگاه پیدا نشد");

        return await Db.Courts.AsNoTracking()
            .Where(c => c.ClubId == clubId)
            .OrderBy(c => c.Id)
            .Select(c => new AdminCourtRowDto(c.Id, c.ClubId, club.Name, c.Name, c.HourlyRate, c.IsActive))
            .ToListAsync(ct);
    }
}

[Route("api/admin/courts")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminCourtsController : ApiControllerBase
{
    private readonly TimeProvider _time;

    public AdminCourtsController(AppDbContext db, TimeProvider time) : base(db) => _time = time;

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
