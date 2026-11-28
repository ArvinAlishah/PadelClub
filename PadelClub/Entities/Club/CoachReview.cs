using PadelClub.Entities;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

public class CoachReview : BaseEntity
{
    public int CoachId { get; set; }
    public Coach Coach { get; set; } = null!;

    public int PlayerProfileId { get; set; }
    public PlayerProfile PlayerProfile { get; set; } = null!;

    public int Rating { get; set; }

    public string? Comment { get; set; }

}