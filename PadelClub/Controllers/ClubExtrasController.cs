using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Controllers;

// مدیریت خدمات جانبی باشگاه (اجاره راکت، توپ، نوشیدنی و…) توسط مالک یا ادمین
[Route("api/clubs/{clubId:int}/extras")]
[Authorize(Policy = Policies.ClubManage)]
public class ClubExtrasController : ApiControllerBase
{
    public ClubExtrasController(AppDbContext db) : base(db) { }

    [HttpGet]
    public async Task<ActionResult<List<ExtraDto>>> List(
        int clubId, [FromQuery] bool all = false, CancellationToken ct = default)
    {
        var access = await CheckAccessAsync(clubId, ct);
        if (access is not null) return access;

        var query = Db.Extras.AsNoTracking().Where(e => e.ClubId == clubId);
        if (!all) query = query.Where(e => e.IsActive);

        var rows = await query.OrderBy(e => e.Id)
            .Select(e => new ExtraDto(e.Id, e.Name, e.Description, (int)e.PricingType, e.Price, e.IsActive))
            .ToListAsync(ct);
        return rows;
    }

    [HttpPost]
    public async Task<ActionResult<ExtraDto>> Create(int clubId, ExtraUpsertDto dto, CancellationToken ct)
    {
        var access = await CheckAccessAsync(clubId, ct);
        if (access is not null) return access;

        var error = Validate(dto);
        if (error is not null) return Error(400, "VALIDATION_ERROR", error);

        var extra = new Extra
        {
            ClubId = clubId,
            Name = dto.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim(),
            PricingType = (ExtraPricingType)dto.PricingType,
            Price = dto.Price,
            IsActive = true
        };
        Db.Extras.Add(extra);
        await Db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(List), new { clubId }, ToDto(extra));
    }

    [HttpPut("{extraId:int}")]
    public async Task<ActionResult<ExtraDto>> Update(int clubId, int extraId, ExtraUpsertDto dto, CancellationToken ct)
    {
        var access = await CheckAccessAsync(clubId, ct);
        if (access is not null) return access;

        var extra = await Db.Extras.FirstOrDefaultAsync(e => e.Id == extraId && e.ClubId == clubId, ct);
        if (extra is null) return Error(404, "EXTRA_NOT_FOUND", "خدمت پیدا نشد");
        if (!extra.IsActive) return Error(409, "EXTRA_INACTIVE", "این خدمت حذف شده است");

        var error = Validate(dto);
        if (error is not null) return Error(400, "VALIDATION_ERROR", error);

        extra.Name = dto.Name.Trim();
        extra.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
        extra.PricingType = (ExtraPricingType)dto.PricingType;
        extra.Price = dto.Price;
        await Db.SaveChangesAsync(ct);
        return ToDto(extra);
    }

    // حذف نرم: رزروهای گذشته نام خدمت را حفظ می‌کنند اما دیگر قابل انتخاب نیست
    [HttpDelete("{extraId:int}")]
    public async Task<IActionResult> Delete(int clubId, int extraId, CancellationToken ct)
    {
        var access = await CheckAccessAsync(clubId, ct);
        if (access is not null) return access;

        var extra = await Db.Extras.FirstOrDefaultAsync(e => e.Id == extraId && e.ClubId == clubId, ct);
        if (extra is null) return Error(404, "EXTRA_NOT_FOUND", "خدمت پیدا نشد");
        if (!extra.IsActive) return NoContent();

        extra.IsActive = false;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<ActionResult?> CheckAccessAsync(int clubId, CancellationToken ct)
    {
        var meta = await Db.Clubs.AsNoTracking()
            .Where(c => c.Id == clubId && c.IsActive)
            .Select(c => new { OwnerUserId = c.RentalOwnerProfile.UserId })
            .FirstOrDefaultAsync(ct);
        if (meta is null) return Error(404, "CLUB_NOT_FOUND", "باشگاه پیدا نشد");
        if (!IsAdmin && meta.OwnerUserId != CurrentUserId)
            return Error(403, "FORBIDDEN", "این باشگاه متعلق به شما نیست");
        return null;
    }

    private static string? Validate(ExtraUpsertDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Name)) return "نام خدمت را وارد کنید";
        if (dto.PricingType != (int)ExtraPricingType.Fixed && dto.PricingType != (int)ExtraPricingType.PerPerson)
            return "نوع قیمت‌گذاری معتبر نیست";
        if (dto.Price < 0 || dto.Price > 100_000_000) return "قیمت معتبر نیست";
        return null;
    }

    private static ExtraDto ToDto(Extra e) => new(
        e.Id, e.Name, e.Description, (int)e.PricingType, e.Price, e.IsActive);
}
