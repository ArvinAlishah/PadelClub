using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// Snapshot قیمت، کمیسیون و سیاست لغو لحظه رزرو (یک به یک با CourtBooking)
public class BookingPriceSnapshot : BaseEntity
{
    public int CourtBookingId { get; set; }
    public CourtBooking CourtBooking { get; set; } = null!;

    public decimal BasePrice { get; set; }
    public decimal ExtrasTotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public int? CouponId { get; set; }

    public decimal TaxAmount { get; set; }
    public decimal GatewayFeeAmount { get; set; }

    public decimal CommissionPercent { get; set; }
    public decimal CommissionAmount { get; set; }

    // سیاست لغو و جزئیات قیمت به صورت JSON
    public string CancellationPolicyJson { get; set; } = null!;
    public string? PricingBreakdownJson { get; set; }

    public DateTime CreatedAt { get; set; }
}
