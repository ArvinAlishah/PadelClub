using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// قانون قیمت‌گذاری - اولویت: Date Override سپس Time Rule سپس قیمت پایه
public class PriceRule : BaseEntity
{
    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;

    public PriceRuleType RuleType { get; set; }

    // برای DateOverride
    public DateTime? Date { get; set; }

    // برای TimeRule
    public DayOfWeek? DayOfWeek { get; set; }
    public TimeSpan? StartTime { get; set; }
    public TimeSpan? EndTime { get; set; }

    public decimal Price { get; set; }

    // عدد کمتر = اولویت بیشتر
    public int Priority { get; set; }
}
