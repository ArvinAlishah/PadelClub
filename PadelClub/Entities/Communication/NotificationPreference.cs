using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities;

// تنظیمات اعلان و ساعات سکوت (یک به یک با User)
public class NotificationPreference : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public bool PushEnabled { get; set; } = true;
    public bool EmailEnabled { get; set; } = true;

    public TimeSpan? QuietHoursStart { get; set; }
    public TimeSpan? QuietHoursEnd { get; set; }
}
