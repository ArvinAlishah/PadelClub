namespace PadelClub.Entities;

// تیم دو نفره. Player1 ثبت‌نام‌کننده و پرداخت‌کننده ورودیه است و Player2 باید دعوت را بپذیرد
public class TournamentTeam : BaseEntity
{
    public int TournamentId { get; set; }
    public Tournament Tournament { get; set; } = null!;

    public int Player1ProfileId { get; set; }
    public PlayerProfile Player1 { get; set; } = null!;

    public int Player2ProfileId { get; set; }
    public PlayerProfile Player2 { get; set; } = null!;

    public string? TeamName { get; set; }
    public TournamentTeamStatus Status { get; set; }

    // رتبه‌بندی اولیه (۱ = قوی‌ترین)
    public int? Seed { get; set; }

    public decimal EntryFeePaid { get; set; }

    // جایگاه نهایی پس از پایان تورنمنت
    public int? FinalPlacement { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? PartnerRespondedAt { get; set; }
}
