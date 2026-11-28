using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Api;
using PadelClub.Data;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Controllers;

public record UserAdminDto(int Id, string Mobile, string Name, string LastName, bool IsActive, List<string> Roles);

public sealed class RoleAssignDto
{
    [Required] public string Role { get; set; } = null!;
}

// مدیریت نقش‌ها؛ هر تغییر TokenVersion را زیاد می‌کند تا توکن‌های قبلی فوراً باطل شوند
[Route("api/admin/users")]
[Authorize(Roles = "Admin,SuperAdmin")]
public class AdminUsersController : ApiControllerBase
{
    public AdminUsersController(AppDbContext db) : base(db) { }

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
        var role = await Db.Roles.FirstOrDefaultAsync(r => r.DisplayName == dto.Role && r.IsActive, ct);
        if (role is null) return Error(400, "INVALID_ROLE", "نقش معتبر نیست");

        // ردیف قبلی (غیرفعال‌شده) دوباره فعال می‌شود چون (UserId, RoleId) یکتاست
        var link = await Db.UserRoles.FirstOrDefaultAsync(r => r.UserId == id && r.RoleId == role.Id, ct);
        if (link is null) Db.UserRoles.Add(new UserRoleEntity { UserId = id, RoleId = role.Id });
        else if (link.IsActive) return NoContent();
        else link.IsActive = true;

        user.TokenVersion++;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}/roles/{role}")]
    public async Task<IActionResult> RemoveRole(int id, string role, CancellationToken ct)
    {
        if (IsPrivileged(role) && !User.IsInRole(AppRoles.SuperAdmin))
            return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند نقش ادمین را بردارد");

        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();

        var links = await Db.UserRoles.Include(r => r.Role)
            .Where(r => r.UserId == id && r.IsActive).ToListAsync(ct);
        var target = links.FirstOrDefault(r => r.Role.DisplayName == role);
        if (target is null) return NotFound();
        if (links.Count == 1) return Error(400, "LAST_ROLE", "حذف آخرین نقش کاربر ممکن نیست");

        target.IsActive = false;
        user.TokenVersion++;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/deactivate")]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct)
    {
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        if (user.Id == CurrentUserId) return Error(400, "SELF", "نمی‌توانید خودتان را غیرفعال کنید");

        user.IsActive = false;
        user.TokenVersion++;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/activate")]
    public async Task<IActionResult> Activate(int id, CancellationToken ct)
    {
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();

        user.IsActive = true;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    private static bool IsPrivileged(string role) => role is AppRoles.Admin or AppRoles.SuperAdmin;
}
