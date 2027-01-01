using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
namespace PadelClub.Controllers;

[Route("api/admin/users")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminUsersController : ApiControllerBase
{
    private readonly ActiveUserCache _activeUsers;

    public AdminUsersController(AppDbContext db, ActiveUserCache activeUsers) : base(db)
    {
        _activeUsers = activeUsers;
    }

    [HttpGet]
    public async Task<PagedResult<UserAdminDto>> Search([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = Db.Users.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(u => u.Mobile.Contains(term) || u.Name.Contains(term) || u.LastName.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(u => u.Id).Skip((p - 1) * size).Take(size)
            .Select(u => new UserAdminDto(u.Id, u.Mobile, u.Name, u.LastName, u.IsActive,
                u.UserRoles.Where(r => r.IsActive).Select(r => r.Role.DisplayName).ToList()))
            .ToListAsync(ct);
        return new PagedResult<UserAdminDto>(items, total, p, size);
    }

    [HttpPost("{id:int}/roles")]
    public async Task<IActionResult> AddRole(int id, RoleAssignDto dto, CancellationToken ct)
    {
        if (IsPrivileged(dto.Role) && !User.IsInRole(AppRoles.SuperAdmin))
            return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند نقش ادمین بدهد");

        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        if (await TargetHasPrivilegedRoleAsync(user.Id, ct) && !User.IsInRole(AppRoles.SuperAdmin))
            return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند نقش کاربران مدیریتی را تغییر دهد");
        var role = await Db.Roles.FirstOrDefaultAsync(r => r.DisplayName == dto.Role && r.IsActive, ct);
        if (role is null) return Error(400, "INVALID_ROLE", "نقش معتبر نیست");

        // ردیف قبلی (غیرفعال‌شده) دوباره فعال می‌شود چون (UserId, RoleId) یکتاست
        var link = await Db.UserRoles.FirstOrDefaultAsync(r => r.UserId == id && r.RoleId == role.Id, ct);
        if (link is null) Db.UserRoles.Add(new UserRoleEntity { UserId = id, RoleId = role.Id });
        else if (link.IsActive) return NoContent();
        else link.IsActive = true;

        user.TokenVersion++;
        Db.AuditLogs.Add(new AuditLog
        {
            UserId = CurrentUserId,
            Action = "user.role.add",
            EntityType = "User",
            EntityId = id.ToString(),
            NewValuesJson = AuditLogFactory.Json(new { role = role.DisplayName }),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            RequestId = HttpContext.TraceIdentifier,
            CreatedAt = DateTime.UtcNow,
        });
        await Db.SaveChangesAsync(ct);
        _activeUsers.Invalidate(id);
        return NoContent();
    }

    [HttpDelete("{id:int}/roles/{role}")]
    public async Task<IActionResult> RemoveRole(int id, string role, CancellationToken ct)
    {
        if (IsPrivileged(role) && !User.IsInRole(AppRoles.SuperAdmin))
            return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند نقش ادمین را بردارد");

        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        if (await TargetHasPrivilegedRoleAsync(user.Id, ct) && !User.IsInRole(AppRoles.SuperAdmin))
            return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند نقش کاربران مدیریتی را تغییر دهد");

        var links = await Db.UserRoles.Include(r => r.Role)
            .Where(r => r.UserId == id && r.IsActive).ToListAsync(ct);
        var target = links.FirstOrDefault(r => r.Role.DisplayName == role);
        if (target is null) return NotFound();
        if (links.Count == 1) return Error(400, "LAST_ROLE", "حذف آخرین نقش کاربر ممکن نیست");

        target.IsActive = false;
        user.TokenVersion++;
        Db.AuditLogs.Add(new AuditLog
        {
            UserId = CurrentUserId,
            Action = "user.role.remove",
            EntityType = "User",
            EntityId = id.ToString(),
            OldValuesJson = AuditLogFactory.Json(new { role = target.Role.DisplayName }),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            RequestId = HttpContext.TraceIdentifier,
            CreatedAt = DateTime.UtcNow,
        });
        await Db.SaveChangesAsync(ct);
        _activeUsers.Invalidate(id);
        return NoContent();
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetOverview(int id, CancellationToken ct)
    {
        var user = await Db.Users.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new
            {
                u.Id, u.Mobile, u.Name, u.LastName, u.Email, u.IsActive, u.LastLoginAt,
                Roles = u.UserRoles.Where(r => r.IsActive).Select(r => r.Role.DisplayName).ToList(),
            })
            .FirstOrDefaultAsync(ct);

        if (user is null) return NotFound();

        var playerProfileId = await Db.PlayerProfiles.AsNoTracking()
            .Where(p => p.UserId == id && p.IsActive)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(ct);

        var bookings = playerProfileId is null
            ? 0
            : await Db.CourtBookings.CountAsync(b => b.BookerPlayerProfileId == playerProfileId, ct);

        var isCoach = user.Roles.Contains(AppRoles.Coach);

        var stats = playerProfileId is null
            ? null
            : await MatchStats.BuildAsync(Db, playerProfileId.Value, ct);

        return Ok(new
        {
            user.Id, user.Mobile, user.Name, user.LastName, user.Email, user.IsActive, user.LastLoginAt,
            user.Roles, Bookings = bookings, IsCoach = isCoach, Stats = stats,
        });
    }

    [HttpPost("{id:int}/deactivate")]
    public async Task<IActionResult> Deactivate(int id, [FromBody] UserActionDto? dto, CancellationToken ct)
    {
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        if (await TargetHasPrivilegedRoleAsync(user.Id, ct) && !User.IsInRole(AppRoles.SuperAdmin))
            return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند کاربران مدیریتی را غیرفعال کند");
        if (user.Id == CurrentUserId) return Error(400, "SELF", "نمی‌توانید خودتان را غیرفعال کنید");

        user.IsActive = false;
        user.TokenVersion++;
        await Db.SaveChangesAsync(ct);
        _activeUsers.Invalidate(id);

        Db.AuditLogs.Add(new AuditLog
        {
            UserId = CurrentUserId,
            Action = "user.deactivate",
            EntityType = "User",
            EntityId = id.ToString(),
            OldValuesJson = AuditLogFactory.Json(new { isActive = true }),
            NewValuesJson = AuditLogFactory.Json(new { isActive = false, reason = dto?.Reason }),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            RequestId = HttpContext.TraceIdentifier,
            CreatedAt = DateTime.UtcNow,
        });
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/activate")]
    public async Task<IActionResult> Activate(int id, [FromBody] UserActionDto? dto, CancellationToken ct)
    {
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        if (await TargetHasPrivilegedRoleAsync(user.Id, ct) && !User.IsInRole(AppRoles.SuperAdmin))
            return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند کاربران مدیریتی را فعال کند");

        user.IsActive = true;
        await Db.SaveChangesAsync(ct);
        _activeUsers.Invalidate(id);

        Db.AuditLogs.Add(new AuditLog
        {
            UserId = CurrentUserId,
            Action = "user.activate",
            EntityType = "User",
            EntityId = id.ToString(),
            OldValuesJson = AuditLogFactory.Json(new { isActive = false }),
            NewValuesJson = AuditLogFactory.Json(new { isActive = true, reason = dto?.Reason }),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            RequestId = HttpContext.TraceIdentifier,
            CreatedAt = DateTime.UtcNow,
        });
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    public record UserActionDto(string? Reason);

    private Task<bool> TargetHasPrivilegedRoleAsync(int userId, CancellationToken ct)
        => Db.UserRoles.AsNoTracking().AnyAsync(r => r.UserId == userId && r.IsActive
            && (r.Role.DisplayName == AppRoles.SuperAdmin || r.Role.DisplayName == AppRoles.Admin), ct);

    private static bool IsPrivileged(string role) => role is AppRoles.Admin or AppRoles.SuperAdmin;
}
