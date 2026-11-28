using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// اختلاف و شکایت
public class Dispute : BaseEntity
{
    public DisputeType Type { get; set; }
    public DisputeStatus Status { get; set; }

    public int? CourtBookingId { get; set; }
    public int? ListingId { get; set; }

    public int OpenedByUserId { get; set; }
    public int? AgainstUserId { get; set; }

    public string Subject { get; set; } = null!;
    public string Description { get; set; } = null!;

    public string? Resolution { get; set; }
    public int? ResolvedByUserId { get; set; }
    public DateTime? ResolvedAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
