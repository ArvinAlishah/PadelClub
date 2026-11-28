using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// فلگ‌های ویژگی
public class FeatureFlag : BaseEntity
{
    public string Key { get; set; } = null!;
    public bool IsEnabled { get; set; }
    public string? Description { get; set; }

    public int? UpdatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; }
}
