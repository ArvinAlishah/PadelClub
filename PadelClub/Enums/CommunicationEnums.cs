namespace PadelClub.Enums;

public enum ConversationType
{
    Direct = 1,
    Listing = 2,
    Coach = 3
}

public enum NotificationType
{
    BookingReminder = 1,
    MatchInvite = 2,
    WaitlistAvailable = 3,
    Refund = 4,
    Settlement = 5,
    Listing = 6,
    System = 7,
    BookingConfirmed = 8,
    Withdrawal = 9,
    Order = 10,
    Tournament = 11,
    Rating = 12,
    Feedback = 13,
    Follow = 14,
    FollowRequest = 15,
    FollowAccepted = 16,
    PostLike = 17,
    PostComment = 18
}

[Flags]
public enum NotificationChannel
{
    InApp = 1,
    Push = 2,
    Email = 4
}
