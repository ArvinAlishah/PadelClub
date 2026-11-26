namespace PadelClub.Enums
{
    public enum CourtBookingStatus
    {
        Pending = 1,
        Confirmed = 2,
        Cancelled = 3,
        Expired = 4
    }
}
public enum BookingPaymentMode
{
    FullPayment = 1,
    SplitPayment = 2
}

public enum CourtBookingStatus
{
    AwaitingMinimumPayment = 1,
    Reserved = 2,
    Confirmed = 3,
    Cancelled = 4,
    Expired = 5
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