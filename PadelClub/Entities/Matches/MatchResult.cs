namespace PadelClub.Entities;

// نتیجه‌ی مچ. ثبت آن اختیاری است و فقط سازنده‌ی بازی می‌تواند آن را ثبت یا ویرایش کند.
// برنده را سرور از روی ست‌ها حساب می‌کند، نه کلاینت. IsActive=false یعنی ادمین نتیجه را باطل کرده است
public class MatchResult : BaseEntity
{
    public int MatchId { get; set; }
    public Match Match { get; set; } = null!;

    public int RecordedByPlayerProfileId { get; set; }
    public PlayerProfile RecordedByPlayerProfile { get; set; } = null!;

    public MatchTeam WinnerTeam { get; set; }
    public DateTime RecordedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    public List<MatchResultSet> Sets { get; set; } = new();
    public List<MatchResultPlayer> Players { get; set; } = new();
}

public class MatchResultSet : BaseEntity
{
    public int MatchResultId { get; set; }
    public MatchResult MatchResult { get; set; } = null!;

    public int SetNumber { get; set; }
    public int TeamAGames { get; set; }
    public int TeamBGames { get; set; }
}

// تیم هر بازیکن و برد/باخت او (برای آمار سریع بدون محاسبه‌ی دوباره)
public class MatchResultPlayer : BaseEntity
{
    public int MatchResultId { get; set; }
    public MatchResult MatchResult { get; set; } = null!;

    public int PlayerProfileId { get; set; }
    public PlayerProfile PlayerProfile { get; set; } = null!;

    public MatchTeam Team { get; set; }
    public bool IsWinner { get; set; }
}
