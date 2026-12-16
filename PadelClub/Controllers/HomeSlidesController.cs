using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Controllers;

// اسلایدهای فعال صفحه اصلی؛ عمومی و بدون نیاز به ورود
[Route("api/home/slides")]
public class HomeSlidesController : ApiControllerBase
{
    private readonly TimeProvider _time;

    public HomeSlidesController(AppDbContext db, TimeProvider time) : base(db) => _time = time;

    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<List<HomeSlideDto>>> List(CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        return await Db.HomeSlides.AsNoTracking()
            .Where(s => s.IsActive
                && (s.StartsAt == null || s.StartsAt <= now)
                && (s.EndsAt == null || s.EndsAt >= now))
            .OrderBy(s => s.DisplayOrder).ThenBy(s => s.Id)
            .Select(s => new HomeSlideDto(s.Id, s.Title, s.Subtitle, s.ImageUrl, s.LinkUrl, s.ButtonText))
            .ToListAsync(ct);
    }
}

[Route("api/admin/home-slides")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminHomeSlidesController : ApiControllerBase
{
    private readonly TimeProvider _time;

    public AdminHomeSlidesController(AppDbContext db, TimeProvider time) : base(db) => _time = time;

    [HttpGet]
    public async Task<ActionResult<List<AdminHomeSlideDto>>> List(CancellationToken ct)
    {
        return await Db.HomeSlides.AsNoTracking()
            .OrderBy(s => s.DisplayOrder).ThenBy(s => s.Id)
            .Select(s => new AdminHomeSlideDto(
                s.Id, s.Title, s.Subtitle, s.ImageUrl, s.LinkUrl, s.ButtonText,
                s.DisplayOrder, s.IsActive, s.StartsAt, s.EndsAt))
            .ToListAsync(ct);
    }

    [HttpPost]
    public async Task<ActionResult<AdminHomeSlideDto>> Create(HomeSlideUpsertDto dto, CancellationToken ct)
    {
        var error = Validate(dto);
        if (error is not null) return Error(400, error.Value.Code, error.Value.Message);

        var now = _time.GetUtcNow().UtcDateTime;
        var slide = new HomeSlide { CreatedAt = now };
        Apply(slide, dto);
        slide.UpdatedAt = now;
        Db.HomeSlides.Add(slide);
        await Db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(List), null, ToDto(slide));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<AdminHomeSlideDto>> Update(int id, HomeSlideUpsertDto dto, CancellationToken ct)
    {
        var slide = await Db.HomeSlides.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (slide is null) return Error(404, "SLIDE_NOT_FOUND", "اسلاید پیدا نشد");

        var error = Validate(dto);
        if (error is not null) return Error(400, error.Value.Code, error.Value.Message);

        Apply(slide, dto);
        slide.UpdatedAt = _time.GetUtcNow().UtcDateTime;
        await Db.SaveChangesAsync(ct);
        return ToDto(slide);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var slide = await Db.HomeSlides.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (slide is null) return Error(404, "SLIDE_NOT_FOUND", "اسلاید پیدا نشد");

        Db.HomeSlides.Remove(slide);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    private static (string Code, string Message)? Validate(HomeSlideUpsertDto dto)
    {
        dto.Title = dto.Title?.Trim() ?? "";
        dto.ImageUrl = dto.ImageUrl?.Trim() ?? "";
        if (dto.Title.Length == 0) return ("VALIDATION_ERROR", "عنوان اسلاید را وارد کنید");
        if (dto.ImageUrl.Length == 0) return ("VALIDATION_ERROR", "تصویر اسلاید را انتخاب کنید");
        if (!IsValidUrl(dto.ImageUrl)) return ("INVALID_IMAGE_URL", "آدرس تصویر معتبر نیست");
        if (!string.IsNullOrWhiteSpace(dto.LinkUrl) && !IsValidUrl(dto.LinkUrl.Trim()))
            return ("INVALID_LINK_URL", "آدرس لینک معتبر نیست");
        if (dto.StartsAt is not null && dto.EndsAt is not null && dto.EndsAt <= dto.StartsAt)
            return ("INVALID_DATE_RANGE", "پایان نمایش باید بعد از شروع آن باشد");
        return null;
    }

    private static bool IsValidUrl(string value)
        => value.StartsWith('/') || Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static void Apply(HomeSlide slide, HomeSlideUpsertDto dto)
    {
        slide.Title = dto.Title.Trim();
        slide.Subtitle = NullIfEmpty(dto.Subtitle);
        slide.ImageUrl = dto.ImageUrl.Trim();
        slide.LinkUrl = NullIfEmpty(dto.LinkUrl);
        slide.ButtonText = NullIfEmpty(dto.ButtonText);
        slide.DisplayOrder = dto.DisplayOrder;
        slide.IsActive = dto.IsActive;
        slide.StartsAt = dto.StartsAt;
        slide.EndsAt = dto.EndsAt;
    }

    private static string? NullIfEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static AdminHomeSlideDto ToDto(HomeSlide s) => new(
        s.Id, s.Title, s.Subtitle, s.ImageUrl, s.LinkUrl, s.ButtonText,
        s.DisplayOrder, s.IsActive, s.StartsAt, s.EndsAt);
}
