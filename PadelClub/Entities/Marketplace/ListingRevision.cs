using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// ویرایش آگهی که منتظر تأیید ادمین است
public class ListingRevision : BaseEntity
{
    public int ListingId { get; set; }
    public Listing Listing { get; set; } = null!;

    // تغییرات پیشنهادی به صورت JSON
    public string ChangesJson { get; set; } = null!;

    public ListingRevisionStatus Status { get; set; }
    public string? RejectionReason { get; set; }

    public int? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
