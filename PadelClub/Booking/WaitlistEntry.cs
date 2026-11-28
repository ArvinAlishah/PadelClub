using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// لیست انتظار برای اسلات پر
public class WaitlistEntry : BaseEntity
{
    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;

    public int PlayerProfileId { get; set; }
    public PlayerProfile PlayerProfile { get; set; } = null!;

    public DateTime DesiredStart { get; set; }
    public DateTime DesiredEnd { get; set; }

    public WaitlistStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? NotifiedAt { get; set; }
}
