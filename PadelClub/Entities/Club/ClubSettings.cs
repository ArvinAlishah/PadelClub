using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// تنظیمات رزرو باشگاه (یک به یک با Club)
public class ClubSettings : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public string Timezone { get; set; } = "Asia/Tehran";

    public int DefaultSlotDurationMinutes { get; set; } = 60;
    public int AdvanceBookingDays { get; set; } = 30;
    public int MinNoticeMinutes { get; set; } = 60;

    public int? MinAge { get; set; }

    // جریمه No-show (اختیاری)
    public decimal? NoShowPenaltyAmount { get; set; }

    // جابه‌جایی رزرو تا چند ساعت قبل از شروع مجاز است
    public int RescheduleAllowedHoursBefore { get; set; } = 24;

    public bool AllowPackages { get; set; }
}
