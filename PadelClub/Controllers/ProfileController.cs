using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
namespace PadelClub.Controllers;

[Route("api/profile")]
public class ProfileController : ApiControllerBase
{
    public ProfileController(AppDbContext db) : base(db) { }

    [HttpGet]
    public async Task<ActionResult<ProfileDto>> Get(CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var dto = await Db.PlayerProfiles.AsNoTracking().Where(p => p.Id == profileId)
            .Select(p => new ProfileDto(p.UserId, p.User.Mobile, p.User.Name, p.User.LastName, p.User.Email,
                p.User.Gender, p.User.CityId, p.User.ProvinceId, p.Id, p.Description, p.AvatarUrl,
                p.SkillLevel, p.DominantHand, p.PreferredSide, p.Status))
            .FirstAsync(ct);
        return dto;
    }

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

        var user = profile.User;
        user.Name = dto.Name.Trim();
        user.LastName = dto.LastName.Trim();
        user.Email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim();
        user.Gender = dto.Gender;
        user.CityId = city.Id;
        user.ProvinceId = city.ProvinceId;

        profile.Description = dto.Description;
        profile.AvatarUrl = dto.AvatarUrl;
        profile.SkillLevel = dto.SkillLevel;
        profile.DominantHand = dto.DominantHand;
        profile.PreferredSide = dto.PreferredSide;
        profile.Status = dto.Status;

        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("stats")]
    public async Task<IActionResult> Stats(CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var stats = await MatchStats.BuildAsync(Db, profileId, ct);
        return Ok(stats);
    }
}
