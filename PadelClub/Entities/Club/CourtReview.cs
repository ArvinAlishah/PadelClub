using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelPlatform.Domain.Entities;

public class CourtReview : BaseEntity
{
    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;

    public int PlayerProfileId { get; set; }
    public PlayerProfile PlayerProfile { get; set; } = null!;

    public int Rating { get; set; }

    public string? Comment { get; set; }
}