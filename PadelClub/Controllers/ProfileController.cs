using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/profile")]
public class ProfileController : ApiControllerBase
{
    private readonly IFileManager _files;
    private readonly TimeProvider _time;

    public ProfileController(AppDbContext db, IFileManager files, TimeProvider time) : base(db)
    {
        _files = files;
        _time = time;
    }

    [HttpGet]
    public async Task<ActionResult<ProfileDto>> Get(CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var row = await Db.PlayerProfiles.AsNoTracking().Where(p => p.Id == profileId)
            .Select(p => new
            {
                p.UserId, p.User.Mobile, p.User.Name, p.User.LastName, p.User.Email, p.User.Gender,
                p.User.CityId, p.User.ProvinceId, p.Id, p.Description, p.AvatarUrl, p.AvatarUpdatedAt,
                p.SkillLevel, p.DominantHand, p.PreferredSide, p.Status
            })
            .FirstAsync(ct);

        return new ProfileDto(
            row.UserId, row.Mobile, row.Name, row.LastName, row.Email, row.Gender,
            row.CityId, row.ProvinceId, row.Id, row.Description,
            AvatarUrls.Versioned(row.AvatarUrl, row.AvatarUpdatedAt),
            row.SkillLevel, row.DominantHand, row.PreferredSide, row.Status, row.AvatarUpdatedAt);
    }

    // Alias مطابق قرارداد فرانت‌اند
    [HttpGet("~/api/auth/me")]
    public Task<ActionResult<ProfileDto>> Me(CancellationToken ct) => Get(ct);

    [HttpPut]
    public async Task<IActionResult> Update(ProfileUpdateDto dto, CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var profile = await Db.PlayerProfiles.Include(p => p.User).FirstAsync(p => p.Id == profileId, ct);

        // ProvinceId همیشه از روی شهر تعیین می‌شود تا ناسازگار نشود
        var city = await Db.Cities.AsNoTracking()
            .Where(c => c.Id == dto.CityId && c.IsActive)
            .Select(c => new { c.Id, c.ProvinceId }).FirstOrDefaultAsync(ct);
        if (city is null) return Error(400, "INVALID_CITY", "شهر معتبر نیست");

        var requestedAvatar = AvatarUrls.StripVersion(dto.AvatarUrl);
        if (!string.IsNullOrEmpty(requestedAvatar) &&
            !requestedAvatar.StartsWith("/uploads/", StringComparison.Ordinal))
            return Error(400, "INVALID_AVATAR_URL", "آدرس تصویر پروفایل معتبر نیست");

        var oldAvatar = profile.AvatarUrl;
        var avatarChanged = !string.Equals(oldAvatar, requestedAvatar, StringComparison.Ordinal);

        var user = profile.User;
        user.Name = dto.Name.Trim();
        user.LastName = dto.LastName.Trim();
        user.Email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim();
        user.Gender = dto.Gender;
        user.CityId = city.Id;
        user.ProvinceId = city.ProvinceId;

        profile.Description = dto.Description;
        if (avatarChanged)
        {
            profile.AvatarUrl = string.IsNullOrEmpty(requestedAvatar) ? null : requestedAvatar;
            profile.AvatarUpdatedAt = _time.GetUtcNow();
        }
        profile.SkillLevel = dto.SkillLevel;
        profile.DominantHand = dto.DominantHand;
        profile.PreferredSide = dto.PreferredSide;
        profile.Status = dto.Status;

        await Db.SaveChangesAsync(ct);

        if (avatarChanged && !string.IsNullOrWhiteSpace(oldAvatar))
            await _files.DeleteAvatarAsync(oldAvatar);

        return NoContent();
    }

    [HttpPost("avatar")]
    [EnableRateLimiting("avatar")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<AvatarStateDto>> UploadAvatar(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return Error(400, "INVALID_UPLOAD", "فایلی انتخاب نشده است");

        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var profile = await Db.PlayerProfiles.FirstAsync(p => p.Id == profileId, ct);
        var oldAvatar = profile.AvatarUrl;

        string newUrl;
        try
        {
            newUrl = await _files.SaveAvatarAsync(file, ct);
        }
        catch (ArgumentException ex)
        {
            return Error(400, "INVALID_IMAGE", ex.Message);
        }

        if (!newUrl.StartsWith("/uploads/avatars/", StringComparison.Ordinal))
        {
            await _files.DeleteAvatarAsync(newUrl);
            return Error(500, "AVATAR_STORAGE_ERROR", "ذخیره تصویر پروفایل با خطا مواجه شد");
        }

        var now = _time.GetUtcNow();
        profile.AvatarUrl = newUrl;
        profile.AvatarUpdatedAt = now;

        try
        {
            await Db.SaveChangesAsync(ct);
        }
        catch
        {
            await _files.DeleteAvatarAsync(newUrl);
            throw;
        }

        if (!string.IsNullOrWhiteSpace(oldAvatar) &&
            !string.Equals(AvatarUrls.StripVersion(oldAvatar), newUrl, StringComparison.Ordinal))
            await _files.DeleteAvatarAsync(oldAvatar);

        return Ok(new AvatarStateDto(AvatarUrls.Versioned(newUrl, now), now));
    }

    [HttpDelete("avatar")]
    [EnableRateLimiting("avatar")]
    public async Task<ActionResult<AvatarStateDto>> DeleteAvatar(CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var profile = await Db.PlayerProfiles.FirstAsync(p => p.Id == profileId, ct);
        var oldAvatar = profile.AvatarUrl;
        var now = _time.GetUtcNow();

        profile.AvatarUrl = null;
        profile.AvatarUpdatedAt = now;
        await Db.SaveChangesAsync(ct);

        if (!string.IsNullOrWhiteSpace(oldAvatar))
            await _files.DeleteAvatarAsync(oldAvatar);

        return Ok(new AvatarStateDto(null, now));
    }

    [HttpGet("stats")]
    public async Task<IActionResult> Stats([FromQuery] int? sportId, CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var stats = await MatchStats.BuildAsync(Db, profileId, ct, sportId);
        return Ok(stats);
    }
}
