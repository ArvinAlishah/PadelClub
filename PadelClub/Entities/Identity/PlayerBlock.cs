namespace PadelClub.Entities;

public class PlayerBlock : BaseEntity
{
    public int BlockerProfileId { get; set; }
    public PlayerProfile Blocker { get; set; } = null!;

    public int BlockedProfileId { get; set; }
    public PlayerProfile Blocked { get; set; } = null!;
}