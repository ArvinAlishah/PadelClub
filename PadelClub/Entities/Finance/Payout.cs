using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// تسویه با باشگاه (هفتگی یا دو هفته‌ای)
public class Payout : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }

    // رزروهای completed
    public decimal GrossAmount { get; set; }
    public decimal RefundsAmount { get; set; }
    public decimal CommissionAmount { get; set; }
    public decimal PenaltiesAmount { get; set; }

    // قابل تسویه = Gross - Refunds - Commission - Penalties
    public decimal NetAmount { get; set; }

    public string? Iban { get; set; }

    public PayoutStatus Status { get; set; }
    public int? ApprovedByUserId { get; set; }
    public string? TrackingCode { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }

    public List<PayoutItem> Items { get; set; } = new();
}
