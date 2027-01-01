namespace PadelClub.Entities;

// یک بازی داخل تورنمنت. در حذفی هر بازی به بازی دور بعد (NextMatch) وصل است
public class TournamentMatch : BaseEntity
{
    public int TournamentId { get; set; }
    public Tournament Tournament { get; set; } = null!;

    public int Round { get; set; }
    public int Position { get; set; }

    public int? Team1Id { get; set; }
    public TournamentTeam? Team1 { get; set; }

    public int? Team2Id { get; set; }
    public TournamentTeam? Team2 { get; set; }

    public int? WinnerTeamId { get; set; }
    public TournamentTeam? WinnerTeam { get; set; }

    // تعداد ست‌های برده‌شده
    public int Team1Sets { get; set; }
    public int Team2Sets { get; set; }

    // نتیجه ست‌ها به صورت JSON: [{"Team1":6,"Team2":4}, ...]
    public string? SetScoresJson { get; set; }

    public TournamentMatchStatus Status { get; set; }

    // زمان‌بندی؛ همراه یک CourtBlock تا زمین در آن بازه رزرو نشود
    public int? CourtId { get; set; }
    public Court? Court { get; set; }
    public DateTime? ScheduledStart { get; set; }
    public DateTime? ScheduledEnd { get; set; }
    public int? CourtBlockId { get; set; }

    // برنده به این بازی و این جایگاه (۱ یا ۲) می‌رود
    public int? NextMatchId { get; set; }
    public TournamentMatch? NextMatch { get; set; }
    public int? NextMatchSlot { get; set; }
}
