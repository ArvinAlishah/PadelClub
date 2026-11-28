using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// کد تخفیف
public class Coupon : BaseEntity
{
    public string Code { get; set; } = null!;

    public DiscountType Type { get; set; }
    public decimal Value { get; set; }
    public decimal? MaxDiscountAmount { get; set; }
    public decimal? MinOrderAmount { get; set; }

    // خالی = همه باشگاه‌ها
    public int? ClubId { get; set; }

    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }

    public int? TotalUsageLimit { get; set; }
    public int? PerUserLimit { get; set; }
    public int UsedCount { get; set; }

    public List<CouponUsage> Usages { get; set; } = new();
}
