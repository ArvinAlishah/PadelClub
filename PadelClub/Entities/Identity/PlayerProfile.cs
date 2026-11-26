using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Enums;

namespace PadelPlatform.Domain.Entities.Identity;

public class PlayerProfile : BaseEntity
{
    public int UserId { get; set; }

    public string? AvatarUrl { get; set; }
    public PlayerSkillLevel? SkillLevel { get; set; }

    public User User { get; set; } = null!;
}
