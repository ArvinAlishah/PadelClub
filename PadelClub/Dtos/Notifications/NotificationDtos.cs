using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record NotificationDto(
    int Id,
    int Type,
    string TypeText,
    string Title,
    string Body,
    string? DataJson,
    bool IsRead,
    DateTime? ReadAt,
    DateTime? SentAt,
    DateTime CreatedAt);

public record UnreadCountDto(int Count);

public record NotificationPreferencesDto(
    bool PushEnabled,
    bool EmailEnabled,
    string? QuietHoursStart,
    string? QuietHoursEnd);

public sealed class UpdateNotificationPreferencesDto
{
    public bool PushEnabled { get; set; } = true;
    public bool EmailEnabled { get; set; } = true;
    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "ساعت سکوت باید به شکل HH:mm باشد")]
    public string? QuietHoursStart { get; set; }
    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "ساعت سکوت باید به شکل HH:mm باشد")]
    public string? QuietHoursEnd { get; set; }
}

public static class NotificationLabels
{
    public static string TypeName(NotificationType type) => type switch
    {
        NotificationType.BookingReminder => "یادآوری رزرو",
        NotificationType.MatchInvite => "دعوت به مچ",
        NotificationType.WaitlistAvailable => "آزاد شدن نوبت",
        NotificationType.Refund => "بازگشت وجه",
        NotificationType.Settlement => "تسویه",
        NotificationType.Listing => "آگهی",
        NotificationType.System => "سیستمی",
        NotificationType.BookingConfirmed => "تأیید رزرو",
        NotificationType.Withdrawal => "برداشت وجه",
        NotificationType.Order => "سفارش",
        NotificationType.Tournament => "تورنمنت",
        NotificationType.Rating => "امتیازدهی",
        NotificationType.Feedback => "بازخورد",
        _ => "اعلان"
    };
}
