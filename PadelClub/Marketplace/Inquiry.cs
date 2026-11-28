using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities;

// استعلام خریدار از فروشنده
public class Inquiry : BaseEntity
{
    public int ListingId { get; set; }
    public Listing Listing { get; set; } = null!;

    public int SenderUserId { get; set; }
    public User SenderUser { get; set; } = null!;

    public string Message { get; set; } = null!;
    public InquiryStatus Status { get; set; }

    // شماره تماس فقط پس از تأیید فروشنده نمایش داده می‌شود
    public bool IsContactShared { get; set; }

    public int? ConversationId { get; set; }

    public DateTime CreatedAt { get; set; }
}
