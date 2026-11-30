namespace PadelClub.Enums;

public enum TournamentFormat
{
    SingleElimination = 1,   // حذفی
    RoundRobin = 2           // لیگ (همه با همه)
}

public enum TournamentStatus
{
    Draft = 1,
    RegistrationOpen = 2,
    RegistrationClosed = 3,
    InProgress = 4,
    Completed = 5,
    Cancelled = 6
}

public enum TournamentTeamStatus
{
    PendingPartner = 1,   // منتظر تأیید هم‌تیمی
    Registered = 2,
    Withdrawn = 3,
    Rejected = 4
}

public enum TournamentMatchStatus
{
    Pending = 1,
    Scheduled = 2,
    Completed = 3,
    Walkover = 4,
    Bye = 5
}
