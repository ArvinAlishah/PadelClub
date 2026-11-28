namespace PadelClub.Enums;

public enum ListingType
{
    CourtForSale = 1,
    ClubForSale = 2,
    LandForSale = 3,
    ClubShare = 4
}

public enum ListingStatus
{
    Draft = 1,
    PendingReview = 2,
    Published = 3,
    Reserved = 4,
    Sold = 5,
    Expired = 6,
    Rejected = 7
}

public enum ListingRevisionStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3
}

public enum OfferStatus
{
    Pending = 1,
    Accepted = 2,
    Rejected = 3,
    Countered = 4,
    Withdrawn = 5,
    Expired = 6
}

public enum VisitRequestStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Completed = 4,
    Cancelled = 5
}

public enum InquiryStatus
{
    Open = 1,
    Answered = 2,
    Closed = 3
}
