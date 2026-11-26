using PadelClub.Enums;
using PadelPlatform.Domain.Common;

public class CourtTimeSlot : BaseEntity
{
    public int CourtId { get; set; }

    public Court Court { get; set; } = null!;

    public DateTime StartTime { get; set; }

    public DateTime EndTime { get; set; }

    public CourtSlotStatus Status { get; set; }
}