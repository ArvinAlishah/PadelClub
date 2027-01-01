namespace PadelClub.Enums;

public enum ClubStatus
{
    Draft = 1,
    PendingReview = 2,
    Approved = 3,
    Rejected = 4,
    Suspended = 5,
    Archived = 6
}

public enum ClubStaffPosition
{
    Manager = 1,
    Receptionist = 2
}

public enum ClosureType
{
    Closed = 1,
    SpecialHours = 2
}

public enum BlockReason
{
    Maintenance = 1,
    PrivateEvent = 2,
    Coaching = 3,
    Tournament = 4,
    Other = 5
}

public enum PriceRuleType
{
    DateOverride = 1,
    TimeRule = 2
}

public enum PriceModifierType
{
    EarlyBird = 1,
    LastMinute = 2
}

public enum ExtraPricingType
{
    Fixed = 1,
    PerPerson = 2
}

public enum PackagePurchaseStatus
{
    Active = 1,
    Exhausted = 2,
    Expired = 3,
    Cancelled = 4
}
