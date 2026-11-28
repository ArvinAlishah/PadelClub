using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// یک پله از سیاست لغو. مثال: 48 ساعت و بیشتر = 100 درصد
public class CancellationPolicyTier : BaseEntity
{
    public int CancellationPolicyId { get; set; }
    public CancellationPolicy CancellationPolicy { get; set; } = null!;

    // اگر زمان باقی‌مانده تا شروع >= این مقدار باشد، این پله اعمال می‌شود
    public int MinHoursBeforeStart { get; set; }

    public decimal RefundPercent { get; set; }
}
