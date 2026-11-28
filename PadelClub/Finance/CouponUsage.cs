using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// استفاده از کد تخفیف
public class CouponUsage : BaseEntity
{
    public int CouponId { get; set; }
    public Coupon Coupon { get; set; } = null!;

    public int UserId { get; set; }
    public int? CourtBookingId { get; set; }

    public decimal DiscountAmount { get; set; }
    public DateTime UsedAt { get; set; }
}
