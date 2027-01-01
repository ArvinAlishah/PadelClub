namespace PadelClub.Enums;

public enum CheckInMethod
{
    QrScan = 1,
    UniqueCode = 2,
    Manual = 3
}

public enum WaitlistStatus
{
    Waiting = 1,
    Notified = 2,
    Fulfilled = 3,
    Expired = 4,
    Cancelled = 5
}

public enum CartStatus
{
    Active = 1,
    CheckedOut = 2,
    Abandoned = 3
}
public enum BookingPaymentMode
{
    FullPayment = 1,
    SplitPayment = 2
}

public enum CourtBookingStatus
{
    PendingPayment = 1,
    Confirmed = 2,
    CheckedIn = 3,
    Completed = 4,
    CancelledByUser = 5,
    CancelledByClub = 6,
    CancelledByAdmin = 7,
    Expired = 8,
    NoShow = 9
}

public enum BookingParticipantStatus
{
    Pending = 1,
    PartiallyPaid = 2,
    Paid = 3,
    Cancelled = 4
}

public enum PaymentStatus
{
    Pending = 1,
    Successful = 2,
    Failed = 3,
    Refunded = 4,
    PartiallyRefunded = 5
}