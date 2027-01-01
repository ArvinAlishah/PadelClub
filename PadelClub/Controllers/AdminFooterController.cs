using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Controllers;

[Route("api/admin/footer")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminFooterController(AppDbContext db, IMemoryCache cache, TimeProvider time) : ApiControllerBase(db)
{
    [HttpGet]
    public async Task<ActionResult<FooterPublicDto>> Get(CancellationToken ct)
        => Ok(await LoadAllAsync(ct));

    [HttpPut("settings")]
    public async Task<ActionResult<FooterSettingsDto>> UpdateSettings(FooterSettingsUpsertDto dto, CancellationToken ct)
    {
        var settings = await Db.FooterSettings.OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
        var old = settings is null ? null : FooterDtos.ToDto(settings);
        if (settings is null)
        {
            settings = new FooterSettings();
            Db.FooterSettings.Add(settings);
        }
        if (!ValidateOptionalUrl(dto.LogoUrl, out var urlError)) return Error(400, "INVALID_URL", urlError);
        settings.BrandName = dto.BrandName.Trim();
        settings.BrandDescription = dto.BrandDescription?.Trim();
        settings.LogoUrl = dto.LogoUrl?.Trim();
        settings.SupportPhone = dto.SupportPhone?.Trim();
        settings.SupportEmail = dto.SupportEmail?.Trim();
        settings.WorkingHours = dto.WorkingHours?.Trim();
        settings.Address = dto.Address?.Trim();
        settings.CopyrightText = dto.CopyrightText.Trim();
        settings.SeoLinksVisibleCount = dto.SeoLinksVisibleCount;
        settings.UpdatedAt = time.GetUtcNow();
        await SaveWithAuditAsync("footer.settings.update", "FooterSettings", settings.Id.ToString(), old, FooterDtos.ToDto(settings), ct);
        return Ok(FooterDtos.ToDto(settings));
    }

    // ---------- Pillars ----------
    [HttpGet("pillars")]
    public async Task<ActionResult<List<FooterPillarDto>>> Pillars(CancellationToken ct)
        => Ok(await Db.FooterPillars.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Id).Select(x => FooterDtos.ToDto(x)).ToListAsync(ct));

    [HttpPost("pillars")]
    public async Task<ActionResult<FooterPillarDto>> CreatePillar(FooterPillarUpsertDto dto, CancellationToken ct)
    {
        if (!ValidateOptionalUrl(dto.IconUrl, out var urlError)) return Error(400, "INVALID_URL", urlError);
        var item = new FooterPillar
        {
            Title = dto.Title.Trim(), Subtitle = dto.Subtitle?.Trim(), IconUrl = dto.IconUrl?.Trim(),
            SortOrder = dto.SortOrder, IsActive = dto.IsActive
        };
        Db.FooterPillars.Add(item);
        await SaveWithAuditAsync("footer.pillar.create", "FooterPillar", null, null, FooterDtos.ToDto(item), ct);
        return Created($"api/admin/footer/pillars/{item.Id}", FooterDtos.ToDto(item));
    }

    [HttpPut("pillars/{id:int}")]
    public async Task<ActionResult<FooterPillarDto>> UpdatePillar(int id, FooterPillarUpsertDto dto, CancellationToken ct)
    {
        var item = await Db.FooterPillars.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return Error(404, "NOT_FOUND", "مورد پیدا نشد");
        if (!ValidateOptionalUrl(dto.IconUrl, out var urlError)) return Error(400, "INVALID_URL", urlError);
        var old = FooterDtos.ToDto(item);
        item.Title = dto.Title.Trim();
        item.Subtitle = dto.Subtitle?.Trim();
        item.IconUrl = dto.IconUrl?.Trim();
        item.SortOrder = dto.SortOrder;
        item.IsActive = dto.IsActive;
        await SaveWithAuditAsync("footer.pillar.update", "FooterPillar", id.ToString(), old, FooterDtos.ToDto(item), ct);
        return Ok(FooterDtos.ToDto(item));
    }

    [HttpDelete("pillars/{id:int}")]
    public async Task<IActionResult> DeletePillar(int id, CancellationToken ct)
    {
        var item = await Db.FooterPillars.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return Error(404, "NOT_FOUND", "مورد پیدا نشد");
        var old = FooterDtos.ToDto(item);
        Db.FooterPillars.Remove(item);
        await SaveWithAuditAsync("footer.pillar.delete", "FooterPillar", id.ToString(), old, null, ct);
        return NoContent();
    }

    // ---------- Columns and Links ----------
    [HttpGet("columns")]
    public async Task<ActionResult<List<FooterColumnDto>>> Columns(CancellationToken ct)
    {
        var rows = await Db.FooterColumns.AsNoTracking().Include(x => x.Links)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync(ct);
        return Ok(rows.Select(FooterDtos.ToDto).ToList());
    }

    [HttpPost("columns")]
    public async Task<ActionResult<FooterColumnDto>> CreateColumn(FooterColumnUpsertDto dto, CancellationToken ct)
    {
        if (dto.Links is not null && !ValidateLinks(dto.Links, out var linkError)) return Error(400, "INVALID_URL", linkError);
        var column = new FooterColumn { Title = dto.Title.Trim(), SortOrder = dto.SortOrder, IsActive = dto.IsActive };
        if (dto.Links is not null)
        {
            foreach (var link in dto.Links)
                column.Links.Add(new FooterLink
                {
                    Label = link.Label.Trim(), Url = link.Url.Trim(), OpenInNewTab = link.OpenInNewTab,
                    SortOrder = link.SortOrder, IsActive = link.IsActive
                });
        }
        Db.FooterColumns.Add(column);
        await Db.SaveChangesAsync(ct);
        await SaveWithAuditAsync("footer.column.create", "FooterColumn", column.Id.ToString(), null, FooterDtos.ToDto(column), ct, save: false);
        return Created($"api/admin/footer/columns/{column.Id}", FooterDtos.ToDto(column));
    }

    [HttpPut("columns/{id:int}")]
    public async Task<ActionResult<FooterColumnDto>> UpdateColumn(int id, FooterColumnUpsertDto dto, CancellationToken ct)
    {
        var column = await Db.FooterColumns.Include(x => x.Links).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (column is null) return Error(404, "NOT_FOUND", "ستون پیدا نشد");
        if (dto.Links is not null && !ValidateLinks(dto.Links, out var linkError)) return Error(400, "INVALID_URL", linkError);
        var old = FooterDtos.ToDto(column);
        column.Title = dto.Title.Trim();
        column.SortOrder = dto.SortOrder;
        column.IsActive = dto.IsActive;
        if (dto.Links is not null)
        {
            Db.FooterLinks.RemoveRange(column.Links);
            column.Links.Clear();
            foreach (var link in dto.Links)
                column.Links.Add(new FooterLink
                {
                    ColumnId = column.Id, Label = link.Label.Trim(), Url = link.Url.Trim(),
                    OpenInNewTab = link.OpenInNewTab, SortOrder = link.SortOrder, IsActive = link.IsActive
                });
        }
        await SaveWithAuditAsync("footer.column.update", "FooterColumn", id.ToString(), old, FooterDtos.ToDto(column), ct);
        return Ok(FooterDtos.ToDto(column));
    }

    [HttpDelete("columns/{id:int}")]
    public async Task<IActionResult> DeleteColumn(int id, CancellationToken ct)
    {
        var column = await Db.FooterColumns.Include(x => x.Links).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (column is null) return Error(404, "NOT_FOUND", "ستون پیدا نشد");
        var old = FooterDtos.ToDto(column);
        Db.FooterColumns.Remove(column);
        await SaveWithAuditAsync("footer.column.delete", "FooterColumn", id.ToString(), old, null, ct);
        return NoContent();
    }

    [HttpPost("columns/{columnId:int}/links")]
    public async Task<ActionResult<FooterLinkDto>> CreateLink(int columnId, FooterLinkUpsertDto dto, CancellationToken ct)
    {
        if (!await Db.FooterColumns.AnyAsync(x => x.Id == columnId, ct)) return Error(404, "NOT_FOUND", "ستون پیدا نشد");
        if (!ValidateRequiredUrl(dto.Url, out var urlError)) return Error(400, "INVALID_URL", urlError);
        var link = new FooterLink
        {
            ColumnId = columnId, Label = dto.Label.Trim(), Url = dto.Url.Trim(),
            OpenInNewTab = dto.OpenInNewTab, SortOrder = dto.SortOrder, IsActive = dto.IsActive
        };
        Db.FooterLinks.Add(link);
        await SaveWithAuditAsync("footer.link.create", "FooterLink", null, null, FooterDtos.ToDto(link), ct);
        return Created($"api/admin/footer/links/{link.Id}", FooterDtos.ToDto(link));
    }

    [HttpPut("links/{id:int}")]
    public async Task<ActionResult<FooterLinkDto>> UpdateLink(int id, FooterLinkUpsertDto dto, CancellationToken ct)
    {
        var link = await Db.FooterLinks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (link is null) return Error(404, "NOT_FOUND", "لینک پیدا نشد");
        if (!ValidateRequiredUrl(dto.Url, out var urlError)) return Error(400, "INVALID_URL", urlError);
        var old = FooterDtos.ToDto(link);
        link.Label = dto.Label.Trim();
        link.Url = dto.Url.Trim();
        link.OpenInNewTab = dto.OpenInNewTab;
        link.SortOrder = dto.SortOrder;
        link.IsActive = dto.IsActive;
        if (dto.ColumnId > 0 && await Db.FooterColumns.AnyAsync(x => x.Id == dto.ColumnId, ct)) link.ColumnId = dto.ColumnId;
        await SaveWithAuditAsync("footer.link.update", "FooterLink", id.ToString(), old, FooterDtos.ToDto(link), ct);
        return Ok(FooterDtos.ToDto(link));
    }

    [HttpDelete("links/{id:int}")]
    public async Task<IActionResult> DeleteLink(int id, CancellationToken ct)
    {
        var link = await Db.FooterLinks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (link is null) return Error(404, "NOT_FOUND", "لینک پیدا نشد");
        var old = FooterDtos.ToDto(link);
        Db.FooterLinks.Remove(link);
        await SaveWithAuditAsync("footer.link.delete", "FooterLink", id.ToString(), old, null, ct);
        return NoContent();
    }

    // ---------- Socials ----------
    [HttpGet("social-links")]
    public async Task<ActionResult<List<FooterSocialLinkDto>>> Socials(CancellationToken ct)
        => Ok(await Db.FooterSocialLinks.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Id).Select(x => FooterDtos.ToDto(x)).ToListAsync(ct));

    [HttpPost("social-links")]
    public async Task<ActionResult<FooterSocialLinkDto>> CreateSocial(FooterSocialLinkUpsertDto dto, CancellationToken ct)
    {
        if (!ValidateRequiredUrl(dto.Url, out var urlError)) return Error(400, "INVALID_URL", urlError);
        if (!ValidateOptionalUrl(dto.IconUrl, out urlError)) return Error(400, "INVALID_URL", urlError);
        var item = new FooterSocialLink
        {
            Title = dto.Title.Trim(), Url = dto.Url.Trim(), IconUrl = dto.IconUrl?.Trim(),
            SortOrder = dto.SortOrder, IsActive = dto.IsActive
        };
        Db.FooterSocialLinks.Add(item);
        await SaveWithAuditAsync("footer.social.create", "FooterSocialLink", null, null, FooterDtos.ToDto(item), ct);
        return Created($"api/admin/footer/social-links/{item.Id}", FooterDtos.ToDto(item));
    }

    [HttpPut("social-links/{id:int}")]
    public async Task<ActionResult<FooterSocialLinkDto>> UpdateSocial(int id, FooterSocialLinkUpsertDto dto, CancellationToken ct)
    {
        var item = await Db.FooterSocialLinks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return Error(404, "NOT_FOUND", "شبکه اجتماعی پیدا نشد");
        if (!ValidateRequiredUrl(dto.Url, out var urlError)) return Error(400, "INVALID_URL", urlError);
        if (!ValidateOptionalUrl(dto.IconUrl, out urlError)) return Error(400, "INVALID_URL", urlError);
        var old = FooterDtos.ToDto(item);
        item.Title = dto.Title.Trim();
        item.Url = dto.Url.Trim();
        item.IconUrl = dto.IconUrl?.Trim();
        item.SortOrder = dto.SortOrder;
        item.IsActive = dto.IsActive;
        await SaveWithAuditAsync("footer.social.update", "FooterSocialLink", id.ToString(), old, FooterDtos.ToDto(item), ct);
        return Ok(FooterDtos.ToDto(item));
    }

    [HttpDelete("social-links/{id:int}")]
    public async Task<IActionResult> DeleteSocial(int id, CancellationToken ct)
    {
        var item = await Db.FooterSocialLinks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return Error(404, "NOT_FOUND", "شبکه اجتماعی پیدا نشد");
        var old = FooterDtos.ToDto(item);
        Db.FooterSocialLinks.Remove(item);
        await SaveWithAuditAsync("footer.social.delete", "FooterSocialLink", id.ToString(), old, null, ct);
        return NoContent();
    }

    // ---------- SEO Links ----------
    [HttpGet("seo-links")]
    public async Task<ActionResult<List<FooterSeoLinkDto>>> SeoLinks(CancellationToken ct)
        => Ok(await Db.FooterSeoLinks.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Id).Select(x => FooterDtos.ToDto(x)).ToListAsync(ct));

    [HttpPost("seo-links")]
    public async Task<ActionResult<FooterSeoLinkDto>> CreateSeo(FooterSeoLinkUpsertDto dto, CancellationToken ct)
    {
        if (!ValidateRequiredUrl(dto.Url, out var urlError)) return Error(400, "INVALID_URL", urlError);
        var item = new FooterSeoLink { Label = dto.Label.Trim(), Url = dto.Url.Trim(), SortOrder = dto.SortOrder, IsActive = dto.IsActive };
        Db.FooterSeoLinks.Add(item);
        await SaveWithAuditAsync("footer.seo.create", "FooterSeoLink", null, null, FooterDtos.ToDto(item), ct);
        return Created($"api/admin/footer/seo-links/{item.Id}", FooterDtos.ToDto(item));
    }

    [HttpPut("seo-links/{id:int}")]
    public async Task<ActionResult<FooterSeoLinkDto>> UpdateSeo(int id, FooterSeoLinkUpsertDto dto, CancellationToken ct)
    {
        var item = await Db.FooterSeoLinks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return Error(404, "NOT_FOUND", "لینک سئو پیدا نشد");
        if (!ValidateRequiredUrl(dto.Url, out var urlError)) return Error(400, "INVALID_URL", urlError);
        var old = FooterDtos.ToDto(item);
        item.Label = dto.Label.Trim();
        item.Url = dto.Url.Trim();
        item.SortOrder = dto.SortOrder;
        item.IsActive = dto.IsActive;
        await SaveWithAuditAsync("footer.seo.update", "FooterSeoLink", id.ToString(), old, FooterDtos.ToDto(item), ct);
        return Ok(FooterDtos.ToDto(item));
    }

    [HttpDelete("seo-links/{id:int}")]
    public async Task<IActionResult> DeleteSeo(int id, CancellationToken ct)
    {
        var item = await Db.FooterSeoLinks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return Error(404, "NOT_FOUND", "لینک سئو پیدا نشد");
        var old = FooterDtos.ToDto(item);
        Db.FooterSeoLinks.Remove(item);
        await SaveWithAuditAsync("footer.seo.delete", "FooterSeoLink", id.ToString(), old, null, ct);
        return NoContent();
    }

    private async Task<FooterPublicDto> LoadAllAsync(CancellationToken ct)
    {
        var settings = await Db.FooterSettings.AsNoTracking().OrderBy(x => x.Id).FirstOrDefaultAsync(ct)
                       ?? new FooterSettings { Id = 1, CopyrightText = "کلیه حقوق این سرویس متعلق به فیکسه است.", SeoLinksVisibleCount = 12, UpdatedAt = DateTimeOffset.UtcNow };
        var pillars = await Db.FooterPillars.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync(ct);
        var columns = await Db.FooterColumns.AsNoTracking().Include(x => x.Links).OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync(ct);
        var socials = await Db.FooterSocialLinks.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync(ct);
        var seo = await Db.FooterSeoLinks.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync(ct);
        return new FooterPublicDto(FooterDtos.ToDto(settings), pillars.Select(FooterDtos.ToDto).ToList(),
            columns.Select(FooterDtos.ToDto).ToList(), socials.Select(FooterDtos.ToDto).ToList(), seo.Select(FooterDtos.ToDto).ToList());
    }

    private async Task SaveWithAuditAsync(string action, string entityType, string? entityId, object? oldValues, object? newValues,
        CancellationToken ct, bool save = true)
    {
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, action, entityType, entityId,
            oldValues is null ? null : AuditLogFactory.Json(oldValues),
            newValues is null ? null : AuditLogFactory.Json(newValues), HttpContext, time));
        if (save) await Db.SaveChangesAsync(ct);
        else await Db.SaveChangesAsync(ct);
        cache.Remove(FooterController.PublicCacheKey);
    }

    private static bool ValidateLinks(List<FooterLinkUpsertDto> links, out string error)
    {
        foreach (var link in links)
            if (!ValidateRequiredUrl(link.Url, out error)) return false;
        error = string.Empty;
        return true;
    }

    private static bool ValidateRequiredUrl(string? url, out string error)
    {
        if (string.IsNullOrWhiteSpace(url)) { error = "آدرس لینک الزامی است"; return false; }
        return ValidateOptionalUrl(url, out error);
    }

    private static bool ValidateOptionalUrl(string? url, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(url)) return true;
        var value = url.Trim();
        if (value.StartsWith('/') && !value.StartsWith("//")) return true;
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            return true;
        error = "آدرس وارد شده معتبر نیست";
        return false;
    }
}
