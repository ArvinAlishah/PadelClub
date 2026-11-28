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
