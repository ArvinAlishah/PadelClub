namespace PadelClub.Entities;

// تورنمنت یا کاپ که باشگاه برگزار می‌کند. تیم‌ها دو نفره‌اند (پدل)
public class Tournament : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public string Title { get; set; } = null!;
    public string? Description { get; set; }
    public string? BannerUrl { get; set; }

    public TournamentFormat Format { get; set; }
    public TournamentStatus Status { get; set; }

    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime RegistrationDeadline { get; set; }

    public int MinTeams { get; set; } = 4;
    public int MaxTeams { get; set; } = 16;

    // ورودیه هر تیم؛ از کیف پول ثبت‌نام‌کننده کسر می‌شود
    public decimal EntryFee { get; set; }
    public string? PrizeDescription { get; set; }

    // شرایط شرکت (اختیاری)
    public GenderEnum? RequiredGender { get; set; }
    public PlayerSkillLevel? MinSkillLevel { get; set; }
    public PlayerSkillLevel? MaxSkillLevel { get; set; }

    public string? CancelReason { get; set; }
    public DateTime CreatedAt { get; set; }

    public List<TournamentTeam> Teams { get; set; } = new();
    public List<TournamentMatch> Matches { get; set; } = new();
}
