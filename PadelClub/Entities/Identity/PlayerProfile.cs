namespace PadelClub.Entities;

public class PlayerProfile : BaseEntity
{
    public int UserId { get; set; }

    // Social
    public string? Username { get; set; }
    public bool IsPrivate { get; set; }

    public string? Description { get; set; }

    public string? AvatarUrl { get; set; }
    public DateTimeOffset? AvatarUpdatedAt { get; set; }

    public PlayerSkillLevel? SkillLevel { get; set; }

    public DominantHand? DominantHand { get; set; }

    public PreferredSide? PreferredSide { get; set; }

    public PlayerStatusEnum Status { get; set; }

    // میانگین امتیاز هم‌بازی‌ها (از MatchPlayerRating) - هنگام ثبت امتیاز به‌روز می‌شود
    public double RatingAverage { get; set; }
    public int RatingCount { get; set; }

    public User User { get; set; } = null!;

    //profileImage
    public List<string>? ProfileImage { set; get; } 

    // Friendships
    public List<PlayerFriendship> FriendshipsAsPlayer1 { get; set; } = new();
    public List<PlayerFriendship> FriendshipsAsPlayer2 { get; set; } = new();

    // Blocks
    public List<PlayerBlock> BlocksInitiated { get; set; } = new();
    public List<PlayerBlock> BlocksReceived { get; set; } = new();

    // Social
    public List<PlayerFollow> FollowsInitiated { get; set; } = new();
    public List<PlayerFollow> FollowsReceived { get; set; } = new();
    public List<Post> Posts { get; set; } = new();
}