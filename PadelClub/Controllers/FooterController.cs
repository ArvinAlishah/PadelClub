using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PadelClub.Data;
using PadelClub.Dtos;

namespace PadelClub.Controllers;

[Route("api/footer")]
[AllowAnonymous]
public class FooterController(AppDbContext db, IMemoryCache cache) : AppControllerBase
{
    public const string PublicCacheKey = "footer:public:v1";

    [HttpGet]
    public async Task<ActionResult<FooterPublicDto>> Get(CancellationToken ct)
    {
        if (cache.TryGetValue(PublicCacheKey, out FooterPublicDto? cached) && cached is not null)
            return cached;

        var dto = await LoadPublicAsync(db, ct);
        cache.Set(PublicCacheKey, dto, TimeSpan.FromMinutes(5));
        return dto;
    }

    public static async Task<FooterPublicDto> LoadPublicAsync(AppDbContext db, CancellationToken ct)
    {
        var settings = await db.FooterSettings.AsNoTracking().OrderBy(x => x.Id).FirstOrDefaultAsync(ct)
                       ?? new Entities.FooterSettings
                       {
                           Id = 1,
                           CopyrightText = "کلیه حقوق این سرویس متعلق به فیکسه است.",
                           SeoLinksVisibleCount = 12,
                           UpdatedAt = DateTimeOffset.UtcNow
                       };
        var pillars = await db.FooterPillars.AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync(ct);
        var columns = await db.FooterColumns.AsNoTracking().Where(x => x.IsActive)
            .Include(x => x.Links.Where(l => l.IsActive))
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync(ct);
        var socials = await db.FooterSocialLinks.AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync(ct);
        var seo = await db.FooterSeoLinks.AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id).Take(settings.SeoLinksVisibleCount).ToListAsync(ct);

        return new FooterPublicDto(
            FooterDtos.ToDto(settings),
            pillars.Select(FooterDtos.ToDto).ToList(),
            columns.Select(FooterDtos.ToDto).ToList(),
            socials.Select(FooterDtos.ToDto).ToList(),
            seo.Select(FooterDtos.ToDto).ToList());
    }
}
