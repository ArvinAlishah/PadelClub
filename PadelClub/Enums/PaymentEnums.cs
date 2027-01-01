namespace PadelClub.Enums;

// نوع موجودیت پرداخت‌شونده برای PaymentTransaction
public enum PaymentTransactionKind
{
    Order = 1,
    GroupPaymentShare = 2
}

public enum PaymentTransactionStatus
{
    Pending = 1,
    Success = 2,
    Failed = 3,
    TimedOut = 4
}

public enum PaymentAttemptStatus
{
    Pending = 1,
    Success = 2,
    Failed = 3,
    NetworkError = 4
}

// تقسیم پرداخت گروهی (دنگی)
public enum GroupPaymentSplitType
{
    Equal = 1,
    Custom = 2
}

public enum GroupPaymentStatus
{
    Pending = 1,
    Completed = 2,
    Expired = 3,
    Cancelled = 4
}

public enum GroupShareStatus
{
    Pending = 1,
    Paid = 2,
    Refunded = 3,
    Expired = 4
}
