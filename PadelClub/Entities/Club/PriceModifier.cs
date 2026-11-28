using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// ضریب/تخفیف خودکار: Early Bird و Last-minute
public class PriceModifier : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public int? CourtId { get; set; }
    public Court? Court { get; set; }

    public PriceModifierType Type { get; set; }

    // درصد تخفیف (مثبت) یا افزایش (منفی)
    public decimal Percent { get; set; }

    // EarlyBird: حداقل ساعت قبل از شروع | LastMinute: حداکثر ساعت قبل از شروع
    public int ThresholdHours { get; set; }
}
