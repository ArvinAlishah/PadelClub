namespace PadelPlatform.Domain.Enums;

public enum MatchPaymentStatus
{
    Pending = 1,       // پرداخت در انتظار
    Paid = 2,           // پرداخت موفق
    Failed = 3,         // پرداخت ناموفق
    Refunded = 4,       // مبلغ بازپرداخت شده
    PartiallyRefunded = 5, // بازپرداخت بخشی از مبلغ
    Cancelled = 6       // پرداخت لغو شده
}