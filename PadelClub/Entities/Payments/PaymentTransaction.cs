using PadelClub.Enums;

namespace PadelClub.Entities;

// تاریخچه پرداخت برای هر موجودیت پرداخت‌شونده (سفارش، سهم پرداخت گروهی و ...)
// بدون FK به جدول مقصد تا مسیر cascade در SQL Server ایجاد نشود
public class PaymentTransaction : BaseEntity
{
    public PaymentTransactionKind Kind { get; set; }
    public int ReferenceId { get; set; }

    public string Gateway { get; set; } = null!;
    public string? Authority { get; set; }
    public string? TrackingCode { get; set; }

    public decimal Amount { get; set; }
    public PaymentTransactionStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public string? Error { get; set; }

    public List<PaymentAttempt> Attempts { get; set; } = new();
}
