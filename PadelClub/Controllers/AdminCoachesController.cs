using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Controllers;

[Route("api/admin/coaches")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminCoachesController : ApiControllerBase
{
    private readonly TimeProvider _time;

    public AdminCoachesController(AppDbContext db, TimeProvider time) : base(db) => _time = time;

    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminCoachRowDto>>> List(
        [FromQuery] bool? verified = null,
        [FromQuery] bool? active = null,
        [FromQuery] string? q = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = Db.Coaches.AsNoTracking();
        if (verified is not null) query = query.Where(c => c.IsVerified == verified);
        if (active is not null) query = query.Where(c => c.IsActive == active);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(c =>
                c.Specialization.Contains(term)
                || c.User.Name.Contains(term)
                || c.User.LastName.Contains(term)
                || c.User.Mobile.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(c => c.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(c => new
            {
                c.Id,
                c.UserId,
                FirstName = c.User.Name,
                LastName = c.User.LastName,
                Mobile = c.User.Mobile,
                c.Specialization,
                c.ExperienceYears,
                c.HourlyRate,
                c.IsVerified,
                c.IsActive,
                c.TotalStudents,
                c.AverageRating
            })
            .ToListAsync(ct);

        var items = rows.Select(c => new AdminCoachRowDto(
            c.Id, c.UserId, $"{c.FirstName} {c.LastName}".Trim(), c.Mobile, c.Specialization,
            c.ExperienceYears, c.HourlyRate, c.IsVerified, c.IsActive, c.TotalStudents, c.AverageRating)).ToList();

        return new PagedResult<AdminCoachRowDto>(items, total, p, size);
    }

    [HttpPost("{id:int}/verify")]
    public Task<IActionResult> Verify(int id, ReasonDto? dto, CancellationToken ct)
        => UpdateAsync(id, "coach.verify", c => { if (c.IsVerified) return false; c.IsVerified = true; return true; },
            "این مربی قبلاً تأیید شده است", dto, ct);

    [HttpPost("{id:int}/unverify")]
    public Task<IActionResult> Unverify(int id, ReasonDto? dto, CancellationToken ct)
        => UpdateAsync(id, "coach.unverify", c => { if (!c.IsVerified) return false; c.IsVerified = false; return true; },
            "این مربی تأیید نشده است", dto, ct);

    [HttpPost("{id:int}/activate")]
    public Task<IActionResult> Activate(int id, ReasonDto? dto, CancellationToken ct)
        => UpdateAsync(id, "coach.activate", c => { if (c.IsActive) return false; c.IsActive = true; return true; },
            "این مربی از قبل فعال است", dto, ct);

    [HttpPost("{id:int}/deactivate")]
    public Task<IActionResult> Deactivate(int id, ReasonDto? dto, CancellationToken ct)
        => UpdateAsync(id, "coach.deactivate", c => { if (!c.IsActive) return false; c.IsActive = false; return true; },
            "این مربی از قبل غیرفعال است", dto, ct);

    private async Task<IActionResult> UpdateAsync(
        int id, string action, Func<Coach, bool> mutate, string invalidStateMessage,
        ReasonDto? dto, CancellationToken ct)
    {
        var reason = dto?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return Error(400, "REASON_REQUIRED", "دلیل این اقدام را وارد کنید");
        if (reason.Length > 1000) return Error(400, "VALIDATION_ERROR", "دلیل بیش از حد طولانی است");

        var coach = await Db.Coaches.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (coach is null) return Error(404, "COACH_NOT_FOUND", "مربی پیدا نشد");

        var oldVerified = coach.IsVerified;
        var oldActive = coach.IsActive;
        if (!mutate(coach)) return Error(409, "INVALID_STATE", invalidStateMessage);

        Db.AuditLogs.Add(AuditLogFactory.Create(
            CurrentUserId, action, "Coach", id.ToString(),
            AuditLogFactory.Json(new { isVerified = oldVerified, isActive = oldActive }),
            AuditLogFactory.Json(new { isVerified = coach.IsVerified, isActive = coach.IsActive, reason }),
            HttpContext, _time));

        await Db.SaveChangesAsync(ct);
        return NoContent();
    }
}

[Route("api/admin/audit")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminAuditController : ApiControllerBase
{
    public AdminAuditController(AppDbContext db) : base(db) { }

    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> List(
        [FromQuery] string? action = null,
        [FromQuery] string? entityType = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = Db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action == action.Trim());
        if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(a => a.EntityType == entityType.Trim());

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(a => new
            {
                a.Id,
                a.UserId,
                UserFirstName = a.UserId == null
                    ? null
                    : Db.Users.Where(u => u.Id == a.UserId).Select(u => u.Name).FirstOrDefault(),
                UserLastName = a.UserId == null
                    ? null
                    : Db.Users.Where(u => u.Id == a.UserId).Select(u => u.LastName).FirstOrDefault(),
                a.Action,
                a.EntityType,
                a.EntityId,
                a.OldValuesJson,
                a.NewValuesJson,
                a.IpAddress,
                a.CreatedAt
            })
            .ToListAsync(ct);

        var items = rows.Select(a => new AuditLogDto(
            a.Id, a.UserId,
            a.UserFirstName is null ? null : $"{a.UserFirstName} {a.UserLastName}".Trim(),
            a.Action, a.EntityType, a.EntityId, a.OldValuesJson, a.NewValuesJson, a.IpAddress, a.CreatedAt)).ToList();

        return new PagedResult<AuditLogDto>(items, total, p, size);
    }
}
