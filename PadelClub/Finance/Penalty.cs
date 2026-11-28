using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// جریمه مالی (لغو توسط مالک، پرداخت نشدن سهم، ...)
public class Penalty : BaseEntity
{
    // کسی که جریمه می‌شود
    public int UserId { get; set; }
    public int? ClubId { get; set; }
    public int? CourtBookingId { get; set; }

    public decimal Amount { get; set; }

    // سهم پلتفرم و سهم جبران‌شده به بازیکن
    public decimal PlatformShareAmount { get; set; }
    public int? BeneficiaryUserId { get; set; }

    public PenaltyReason Reason { get; set; }
    public PenaltyStatus Status { get; set; }
    public string? Note { get; set; }

    // در صورت کسر از تسویه
    public int? DeductedFromPayoutId { get; set; }

    public DateTime CreatedAt { get; set; }
}
