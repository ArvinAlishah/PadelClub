using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities;

// اعلان (Push، ایمیل، درون‌برنامه) - بدون پیامک
public class Notification : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public NotificationType Type { get; set; }
    public NotificationChannel Channels { get; set; }

    public string Title { get; set; } = null!;
    public string Body { get; set; } = null!;

    // داده برای Deep Link (مثلا شناسه رزرو)
    public string? DataJson { get; set; }

    // اعلان تراکنشی در ساعات سکوت هم ارسال می‌شود
    public bool IsTransactional { get; set; }

    public bool IsRead { get; set; }
    public DateTime? ReadAt { get; set; }
    public DateTime? SentAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
