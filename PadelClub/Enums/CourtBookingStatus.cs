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
    Refunded = 4
}