using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public sealed class CreateFeedbackDto
{
    public int Type { get; set; }

    [Required(ErrorMessage = "موضوع بازخورد را وارد کنید"), MaxLength(200)]
    public string Subject { get; set; } = null!;

    [Required(ErrorMessage = "متن بازخورد را وارد کنید"), MaxLength(4000)]
    public string Message { get; set; } = null!;
}

public record FeedbackDto(
    int Id,
    int Type,
    string TypeText,
    int Status,
    string StatusText,
    string Subject,
    string Message,
    string? AdminResponse,
    DateTime CreatedAt,
    DateTime? ResolvedAt);

public sealed class ResolveFeedbackDto
{
    public int Status { get; set; }

    [MaxLength(4000)]
    public string? Response { get; set; }
}

public static class FeedbackLabels
{
    public static string TypeName(FeedbackType type) => type switch
    {
        FeedbackType.Suggestion => "پیشنهاد",
        FeedbackType.BugReport => "گزارش خطا",
        FeedbackType.Complaint => "شکایت",
        _ => "بازخورد"
    };

    public static string StatusName(FeedbackStatus status) => status switch
    {
        FeedbackStatus.Pending => "در انتظار بررسی",
        FeedbackStatus.InReview => "در حال بررسی",
        FeedbackStatus.Resolved => "پاسخ داده شد",
        FeedbackStatus.Closed => "بسته شده",
        _ => "نامشخص"
    };
}
