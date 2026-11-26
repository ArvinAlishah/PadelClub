using PadelClub.Enums;
using PadelPlatform.Domain.Common;


namespace PadelPlatform.Domain.Entities.Identity;

public class PlayerProfile : BaseEntity
{
    public int UserId { get; set; }

    public string? Description {  get; set; }


    public string? AvatarUrl { get; set; }

    public PlayerSkillLevel? SkillLevel { get; set; }

    public PlayerStatusEnum Status { get; set; }


    public User User { get; set; } = null!;
}
