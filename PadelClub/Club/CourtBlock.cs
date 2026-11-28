using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// مسدودسازی اسلات توسط مالک (تعمیر، رویداد خصوصی، مربی‌گری، تورنمنت)
public class CourtBlock : BaseEntity
{
    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;

    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }

    public BlockReason Reason { get; set; }
    public string? Note { get; set; }

    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}
