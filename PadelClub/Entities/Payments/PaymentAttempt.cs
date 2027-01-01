using PadelClub.Enums;

namespace PadelClub.Entities;

// هر تلاش درخواست/تأیید درگاه به‌صورت جداگانه ثبت می‌شود
public class PaymentAttempt : BaseEntity
{
    public int PaymentTransactionId { get; set; }
    public PaymentTransaction PaymentTransaction { get; set; } = null!;

    public int AttemptNo { get; set; }
    public PaymentAttemptStatus Status { get; set; }
    public string? Detail { get; set; }

    public DateTime RequestedAt { get; set; }
    public DateTime? VerifiedAt { get; set; }
}
