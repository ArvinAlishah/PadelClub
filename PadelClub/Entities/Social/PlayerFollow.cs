namespace PadelClub.Entities;

public class PlayerFollow : BaseEntity
{
    public int FollowerProfileId { get; set; }
    public PlayerProfile Follower { get; set; } = null!;

    public int FollowingProfileId { get; set; }
    public PlayerProfile Following { get; set; } = null!;

    public FollowStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? RespondedAt { get; set; }
}
