using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// بازه‌های خالی مربی که بازیکن می‌تواند رزرو کند
public class CoachAvailability : BaseEntity
{
    public int CoachId { get; set; }
    public Coach Coach { get; set; } = null!;

    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }

    public CoachSlotStatus Status { get; set; }

    // در صورت رزرو شدن
    public int? ReservedByPlayerProfileId { get; set; }
    public int? CourtBookingId { get; set; }

    public DateTime CreatedAt { get; set; }
}
