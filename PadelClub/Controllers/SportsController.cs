using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Controllers;

[Route("api/sports")]
[AllowAnonymous]
public class SportsController(AppDbContext db) : AppControllerBase
{
    [HttpGet]
    public async Task<List<SportDto>> List([FromQuery] int? cityId, CancellationToken ct = default)
    {
        var city = cityId is > 0 ? cityId : null;
        return await db.Sports.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.DisplayOrder).ThenBy(s => s.Id)
            .Select(s => new SportDto(
                s.Id, s.Name, s.Slug, s.IconUrl, s.DisplayOrder,
                s.Courts.Count(c => c.IsActive && c.Club.IsActive && c.Club.Status == ClubStatus.Approved
                    && (city == null || c.Club.CityId == city))))
            .ToListAsync(ct);
    }
}

[Route("api/admin/sports")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminSportsController(AppDbContext db, TimeProvider time) : AppControllerBase
{
    private const string SlugPattern = @"^[a-z0-9]+(?:-[a-z0-9]+)*$";

    [HttpGet]
    public async Task<List<AdminSportRowDto>> List(CancellationToken ct)
        => await db.Sports.AsNoTracking()
            .OrderBy(s => s.DisplayOrder).ThenBy(s => s.Id)
            .Select(s => new AdminSportRowDto(s.Id, s.Name, s.Slug, s.IconUrl, s.DisplayOrder, s.IsActive,
                s.Courts.Count(c => c.IsActive)))
            .ToListAsync(ct);

    [HttpPost]
    public async Task<ActionResult<AdminSportRowDto>> Create(SportUpsertDto dto, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.SuperAdmin))
            return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند ورزش جدید ایجاد کند");

        var error = await ValidateAsync(dto, null, ct);
        if (error is not null) return Error(error.Status, error.Code, error.Message);

        var sport = new Sport
        {
            Name = dto.Name.Trim(),
            Slug = dto.Slug.Trim().ToLowerInvariant(),
            IconUrl = string.IsNullOrWhiteSpace(dto.IconUrl) ? null : dto.IconUrl.Trim(),
            DisplayOrder = dto.DisplayOrder,
            IsActive = dto.IsActive
        };
        db.Sports.Add(sport);
        await db.SaveChangesAsync(ct);
        db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "sport.create", "Sport", sport.Id.ToString(), null,
            AuditLogFactory.Json(new { sport.Name, sport.Slug, sport.IconUrl, sport.DisplayOrder, sport.IsActive }),
            HttpContext, time));
        await db.SaveChangesAsync(ct);

        var row = new AdminSportRowDto(sport.Id, sport.Name, sport.Slug, sport.IconUrl, sport.DisplayOrder,
            sport.IsActive, 0);
        return Created($"/api/admin/sports/{sport.Id}", row);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, SportUpsertDto dto, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.SuperAdmin))
            return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند ورزش را ویرایش کند");

        var sport = await db.Sports.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sport is null) return Error(404, "SPORT_NOT_FOUND", "ورزش پیدا نشد");

        var error = await ValidateAsync(dto, id, ct);
        if (error is not null) return Error(error.Status, error.Code, error.Message);
        if (!dto.IsActive && sport.IsActive)
        {
            var stateError = await DeactivateErrorAsync(id, ct);
            if (stateError is not null) return Error(stateError.Status, stateError.Code, stateError.Message);
        }

        var old = new { sport.Name, sport.Slug, sport.IconUrl, sport.DisplayOrder, sport.IsActive };
        sport.Name = dto.Name.Trim();
        sport.Slug = dto.Slug.Trim().ToLowerInvariant();
        sport.IconUrl = string.IsNullOrWhiteSpace(dto.IconUrl) ? null : dto.IconUrl.Trim();
        sport.DisplayOrder = dto.DisplayOrder;
        sport.IsActive = dto.IsActive;
        db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "sport.update", "Sport", id.ToString(),
            AuditLogFactory.Json(old),
            AuditLogFactory.Json(new { sport.Name, sport.Slug, sport.IconUrl, sport.DisplayOrder, sport.IsActive }),
            HttpContext, time));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.SuperAdmin))
            return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند ورزش را حذف کند");

        var sport = await db.Sports.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sport is null) return Error(404, "SPORT_NOT_FOUND", "ورزش پیدا نشد");
        if (!sport.IsActive) return NoContent();

        var stateError = await DeactivateErrorAsync(id, ct);
        if (stateError is not null) return Error(stateError.Status, stateError.Code, stateError.Message);

        sport.IsActive = false;
        db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "sport.deactivate", "Sport", id.ToString(),
            AuditLogFactory.Json(new { isActive = true }), AuditLogFactory.Json(new { isActive = false }),
            HttpContext, time));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<CourtRuleError?> ValidateAsync(SportUpsertDto dto, int? excludeId, CancellationToken ct)
    {
        var name = dto.Name.Trim();
        if (name.Length == 0) return new(400, "VALIDATION_ERROR", "نام ورزش الزامی است");
        if (name.Length > 100) return new(400, "VALIDATION_ERROR", "نام ورزش بیش از حد طولانی است");

        var slug = dto.Slug.Trim().ToLowerInvariant();
        if (slug.Length == 0 || slug.Length > 60 || !Regex.IsMatch(slug, SlugPattern))
            return new(400, "INVALID_SLUG", "نامک فقط حروف کوچک انگلیسی، عدد و خط تیره می‌پذیرد");

        if (dto.DisplayOrder is < 0 or > 1000)
            return new(400, "VALIDATION_ERROR", "ترتیب نمایش باید بین ۰ تا ۱۰۰۰ باشد");

        var nameTaken = await db.Sports.AnyAsync(s => (excludeId == null || s.Id != excludeId)
            && s.Name.ToLower() == name.ToLower(), ct);
        if (nameTaken) return new(409, "DUPLICATE_NAME", "ورزشی با این نام قبلاً ثبت شده است");

        var slugTaken = await db.Sports.AnyAsync(s => (excludeId == null || s.Id != excludeId) && s.Slug == slug, ct);
        if (slugTaken) return new(409, "DUPLICATE_SLUG", "این نامک قبلاً استفاده شده است");

        return null;
    }

    private async Task<CourtRuleError?> DeactivateErrorAsync(int id, CancellationToken ct)
    {
        if (await db.Courts.AnyAsync(c => c.SportId == id && c.IsActive, ct))
            return new(409, "HAS_ACTIVE_COURTS", "این ورزش زمین فعال دارد؛ ابتدا زمین‌ها را غیرفعال یا منتقل کنید");
        if (!await db.Sports.AnyAsync(s => s.IsActive && s.Id != id, ct))
            return new(409, "LAST_ACTIVE_SPORT", "حداقل یک ورزش فعال باید باقی بماند");
        return null;
    }
}
