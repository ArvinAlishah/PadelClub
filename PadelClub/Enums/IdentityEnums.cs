namespace PadelClub.Enums;

public enum KycType
{
    Individual = 1,
    Legal = 2
}

public enum KycStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3
}

public enum KycFileType
{
    NationalCardFront = 1,
    NationalCardBack = 2,
    CompanyRegistration = 3,
    RepresentativeId = 4,
    Other = 5
}

public enum DevicePlatform
{
    Web = 1,
    Android = 2,
    iOS = 3
}

public enum CoachSlotStatus
{
    Open = 1,
    Reserved = 2,
    Cancelled = 3
}
