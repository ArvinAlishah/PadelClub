using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities;
using PadelPlatform.Domain.Entities.Identity;

public class PlayerProfile : BaseEntity
{
    public int UserId { get; set; }

    public string? Description { get; set; }

    public string? AvatarUrl { get; set; }

    public PlayerSkillLevel? SkillLevel { get; set; }

    public PlayerStatusEnum Status { get; set; }

    public User User { get; set; } = null!;

    //profileImage
    public List<string>? ProfileImage { set; get; } 


    // Friendships
    public List<PlayerFriendship> FriendshipsAsPlayer1 { get; set; } = new();
    public List<PlayerFriendship> FriendshipsAsPlayer2 { get; set; } = new();

    // Blocks
    public List<PlayerBlock> BlocksInitiated { get; set; } = new();
    public List<PlayerBlock> BlocksReceived { get; set; } = new();
}