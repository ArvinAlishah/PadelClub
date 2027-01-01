using System.ComponentModel.DataAnnotations;
using System.Text.Json;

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

public record NotificationPreviewItemDto(
    int Id,
    int Type,
    string TypeText,
    string Title,
    string ShortMessage,
    string Icon,
    bool IsRead,
    string? TargetUrl,
    DateTime CreatedAt);

public record NotificationPreviewDto(int UnreadCount, List<NotificationPreviewItemDto> Items);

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
        NotificationType.Follow => "دنبال‌کننده جدید",
        NotificationType.FollowRequest => "درخواست دنبال کردن",
        NotificationType.FollowAccepted => "پذیرش درخواست دنبال کردن",
        NotificationType.PostLike => "پسند",
        NotificationType.PostComment => "دیدگاه جدید",
        _ => "اعلان"
    };

    public static string IconKey(NotificationType type) => type switch
    {
        NotificationType.BookingReminder or NotificationType.BookingConfirmed => "booking",
        NotificationType.MatchInvite => "match",
        NotificationType.WaitlistAvailable => "waitlist",
        NotificationType.Refund or NotificationType.Withdrawal or NotificationType.Settlement => "wallet",
        NotificationType.Listing => "listing",
        NotificationType.Order => "order",
        NotificationType.Tournament => "tournament",
        NotificationType.Rating => "rating",
        NotificationType.Feedback => "feedback",
        NotificationType.Follow or NotificationType.FollowRequest or NotificationType.FollowAccepted => "follow",
        NotificationType.PostLike => "like",
        NotificationType.PostComment => "comment",
        _ => "system"
    };

    public static string ShortMessage(string? body, int maxLength = 120)
    {
        var text = (body ?? string.Empty).ReplaceLineEndings(" ").Trim();
        return text.Length <= maxLength ? text : text[..(maxLength - 1)].TrimEnd() + "…";
    }

    public static string? TargetUrl(string? dataJson)
    {
        if (string.IsNullOrWhiteSpace(dataJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(dataJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            foreach (var key in new[] { "targetUrl", "url" })
                if (root.TryGetProperty(key, out var direct) && direct.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(direct.GetString()))
                    return direct.GetString();
            foreach (var (key, prefix) in new[]
                     {
                         ("bookingId", "/bookings/"), ("orderId", "/orders/"), ("matchId", "/matches/"),
                         ("tournamentId", "/tournaments/"), ("postId", "/posts/")
                     })
                if (root.TryGetProperty(key, out var idElement) && TryReadInt(idElement, out var id))
                    return prefix + id;
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryReadInt(JsonElement element, out int value)
    {
        if (element.ValueKind == JsonValueKind.Number) return element.TryGetInt32(out value);
        if (element.ValueKind == JsonValueKind.String) return int.TryParse(element.GetString(), out value);
        value = 0;
        return false;
    }
}
