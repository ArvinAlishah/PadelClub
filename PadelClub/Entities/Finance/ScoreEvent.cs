using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// رویداد امتیاز (منفی/مثبت) برای باشگاه یا بازیکن
public class ScoreEvent : BaseEntity
{
    public ScoreSubjectType SubjectType { get; set; }

    public int? ClubId { get; set; }
    public Club? Club { get; set; }

    public int? PlayerProfileId { get; set; }
    public PlayerProfile? PlayerProfile { get; set; }

    public int Delta { get; set; }
    public ScoreReason Reason { get; set; }

    public int? CourtBookingId { get; set; }
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; }
}
