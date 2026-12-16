namespace PadelClub.Entities
{
    // نتیجه‌ی ثبت‌شده‌ی یک مچ؛ مجموعه‌ها به صورت JSON در ستون SetsJson ذخیره می‌شوند
    public class MatchResult : BaseEntity
    {
        public int MatchId { get; set; }
        public Match Match { get; set; } = null!;

        public int WinnerTeam { get; set; }

        public List<MatchResultPlayer> Players { get; set; } = new();

        public List<MatchResultSet> Sets { get; set; } = new();

        public DateTime RecordedAt { get; set; }

        // حذف منطقی توسط ادمین (نتیجه باطل شده)
        public bool IsVoided { get; set; }

        public string? VoidReason { get; set; }

        public DateTime? VoidedAt { get; set; }

        public int? VoidedByUserId { get; set; }
    }

    public class MatchResultPlayer : BaseEntity
    {
        public int MatchResultId { get; set; }
        public MatchResult MatchResult { get; set; } = null!;

        public int PlayerProfileId { get; set; }
        public PlayerProfile PlayerProfile { get; set; } = null!;

        public int Team { get; set; }

        public bool IsWinner { get; set; }
    }

    public class MatchResultSet : BaseEntity
    {
        public int MatchResultId { get; set; }
        public MatchResult MatchResult { get; set; } = null!;

        public int SortOrder { get; set; }

        public int TeamA { get; set; }

        public int TeamB { get; set; }
    }
}
