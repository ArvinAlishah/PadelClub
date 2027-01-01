using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record ProfileDto(
    int UserId, string Mobile, string Name, string LastName, string? Email, GenderEnum Gender,
    int CityId, int ProvinceId, int PlayerProfileId, string? Description, string? AvatarUrl,
    PlayerSkillLevel? SkillLevel, DominantHand? DominantHand, PreferredSide? PreferredSide, PlayerStatusEnum Status,
    DateTimeOffset? AvatarUpdatedAt);

public record AvatarStateDto(string? AvatarUrl, DateTimeOffset? AvatarUpdatedAt);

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
    public DominantHand? DominantHand { get; set; }
    public PreferredSide? PreferredSide { get; set; }
    public PlayerStatusEnum Status { get; set; }
}
