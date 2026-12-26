namespace PadelClub.Entities;

// بازخورد، پیشنهاد یا گزارش خطای کاربر که ادمین آن را بررسی و پاسخ می‌دهد
public class Feedback : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public FeedbackType Type { get; set; }
    public FeedbackStatus Status { get; set; } = FeedbackStatus.Pending;
    public string Subject { get; set; } = null!;
    public string Message { get; set; } = null!;
    public string? AdminResponse { get; set; }
    public int? ResolvedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
