using PadelClub.Api;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Enums;

namespace PadelClub.Controllers;

public record ProfileDto(
    int UserId, string Mobile, string Name, string LastName, string? Email, GenderEnum Gender,
    int CityId, int ProvinceId, int PlayerProfileId, string? Description, string? AvatarUrl,
    PlayerSkillLevel? SkillLevel, PlayerStatusEnum Status);

public sealed class ProfileUpdateDto
{
    [Required, MaxLength(100)] public string Name { get; set; } = null!;
    [Required, MaxLength(100)] public string LastName { get; set; } = null!;
    [EmailAddress, MaxLength(256)] public string? Email { get; set; }
    public GenderEnum Gender { get; set; }
    public int CityId { get; set; }
    [MaxLength(2000)] public string? Description { get; set; }
    [MaxLength(1000)] public string? AvatarUrl { get; set; }
    public PlayerSkillLevel? SkillLevel { get; set; }
    public PlayerStatusEnum Status { get; set; }
}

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
                p.SkillLevel, p.Status))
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
        profile.Status = dto.Status;

        await Db.SaveChangesAsync(ct);
        return NoContent();
    }
}
