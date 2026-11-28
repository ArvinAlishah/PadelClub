using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities;

// درخواست بازدید حضوری
public class VisitRequest : BaseEntity
{
    public int ListingId { get; set; }
    public Listing Listing { get; set; } = null!;

    public int RequesterUserId { get; set; }
    public User RequesterUser { get; set; } = null!;

    public DateTime PreferredAt { get; set; }
    public string? Note { get; set; }

    public VisitRequestStatus Status { get; set; }
    public DateTime? ScheduledAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
