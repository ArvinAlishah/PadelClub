using PadelClub.Enums;

namespace PadelClub.Entities;

public class CourtReview : BaseEntity
{
    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;

    public int? PlayerProfileId { get; set; }
    public PlayerProfile? PlayerProfile { get; set; }

    public string AuthorName { get; set; } = "بازیکن مهمان";

    public int Rating { get; set; }

    public string? Comment { get; set; }

    public ReviewStatus Status { get; set; } = ReviewStatus.Approved;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? RequesterHash { get; set; }
}
