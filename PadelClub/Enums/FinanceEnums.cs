namespace PadelClub.Enums;

public enum LedgerEntryType
{
    TopUp = 1,
    BookingPayment = 2,
    Refund = 3,
    Withdrawal = 4,
    Commission = 5,
    Penalty = 6,
    Settlement = 7,
    Adjustment = 8,
    MatchSharePayment = 9,
    OrderPayment = 10,
    TournamentEntry = 11
}

public enum LedgerDirection
{
    Credit = 1,
    Debit = 2
}

public enum TopUpStatus
{
    Pending = 1,
    Successful = 2,
    Failed = 3
}

public enum PaymentMethod
{
    Wallet = 1,
    Gateway = 2,
    Mixed = 3
}

public enum WithdrawalStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Paid = 4,
    Failed = 5
}

public enum RefundReason
{
    UserCancellation = 1,
    ClubCancellation = 2,
    AdminCancellation = 3,
    PaymentAfterExpiry = 4,
    ClubSuspension = 5,
    Other = 6
}

public enum RefundDestination
{
    Wallet = 1,
    Gateway = 2
}

public enum RefundStatus
{
    Pending = 1,
    Completed = 2,
    Failed = 3
}

public enum PayoutStatus
{
    Draft = 1,
    Approved = 2,
    Paid = 3,
    Failed = 4,
    Cancelled = 5
}

public enum DiscountType
{
    Percent = 1,
    FixedAmount = 2
}

public enum PenaltyReason
{
    OwnerBlockWithBookings = 1,
    CourtDeactivated = 2,
    UnpaidSplitShare = 3,
    NoShow = 4,
    Other = 5
}

public enum PenaltyStatus
{
    Pending = 1,
    Charged = 2,
    Waived = 3
}

public enum ScoreSubjectType
{
    Club = 1,
    Player = 2
}

public enum ScoreReason
{
    Cancellation = 1,
    FrequentCancellation = 2,
    NoShow = 3,
    Suspension = 4,
    GoodReview = 5,
    EmptyDays = 6,
    Other = 7
}
