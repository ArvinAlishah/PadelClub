using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// ریز رزروهای هر تسویه
public class PayoutItem : BaseEntity
{
    public int PayoutId { get; set; }
    public Payout Payout { get; set; } = null!;

    public int CourtBookingId { get; set; }
    public CourtBooking CourtBooking { get; set; } = null!;

    public decimal Amount { get; set; }
    public decimal CommissionAmount { get; set; }
}
