using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public sealed class TournamentSearchQuery
{
    public int? CityId { get; set; }
    public int? ClubId { get; set; }
    public TournamentStatus? Status { get; set; }
    public string? Q { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class TournamentUpsertDto
{
    // فقط هنگام ساخت استفاده می‌شود
    public int ClubId { get; set; }

    [Required, MaxLength(200)] public string Title { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }
    [MaxLength(1000)] public string? BannerUrl { get; set; }
    public TournamentFormat Format { get; set; } = TournamentFormat.SingleElimination;

    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime RegistrationDeadline { get; set; }

    [Range(2, 64)] public int MinTeams { get; set; } = 4;
    [Range(2, 64)] public int MaxTeams { get; set; } = 16;
    [Range(0, 1_000_000_000)] public decimal EntryFee { get; set; }
    [MaxLength(1000)] public string? PrizeDescription { get; set; }

    public GenderEnum? RequiredGender { get; set; }
    public PlayerSkillLevel? MinSkillLevel { get; set; }
    public PlayerSkillLevel? MaxSkillLevel { get; set; }
}

public sealed class TeamRegisterDto
{
    public int PartnerPlayerProfileId { get; set; }
    [MaxLength(100)] public string? TeamName { get; set; }
}

public sealed class TeamRespondDto
{
    public bool Accept { get; set; }
}

public sealed class SeedItemDto
{
    public int TeamId { get; set; }
    [Range(1, 64)] public int Seed { get; set; }
}

public sealed class SeedsUpdateDto
{
    [Required] public List<SeedItemDto> Seeds { get; set; } = new();
}

public sealed class ScheduleMatchDto
{
    public int CourtId { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
}

public sealed class SetScoreDto
{
    [Range(0, 7)] public int Team1 { get; set; }
    [Range(0, 7)] public int Team2 { get; set; }
}

public sealed class MatchResultDto
{
    [Required] public List<SetScoreDto> Sets { get; set; } = new();
}

public sealed class WalkoverDto
{
    public int WinnerTeamId { get; set; }
}

public sealed class TournamentCancelDto
{
    [Required, MaxLength(1000)] public string Reason { get; set; } = null!;
}

public record TournamentCardDto(int Id, int ClubId, string ClubName, string CityName, string Title, string? BannerUrl,
    TournamentFormat Format, TournamentStatus Status, DateTime StartDate, DateTime EndDate, DateTime RegistrationDeadline,
    decimal EntryFee, string? PrizeDescription, int TeamsCount, int MaxTeams, GenderEnum? RequiredGender,
    PlayerSkillLevel? MinSkillLevel, PlayerSkillLevel? MaxSkillLevel);

public record PlayerMiniDto(int PlayerProfileId, string Name, string? AvatarUrl, double RatingAverage);

public record TournamentTeamDto(int Id, string Name, TournamentTeamStatus Status, int? Seed, int? FinalPlacement,
    PlayerMiniDto Player1, PlayerMiniDto Player2);

public record TournamentMatchDto(int Id, int Round, int Position, int? Team1Id, string? Team1Name, int? Team2Id,
    string? Team2Name, int? WinnerTeamId, int Team1Sets, int Team2Sets, List<SetScoreDto> Sets,
    TournamentMatchStatus Status, int? CourtId, string? CourtName, DateTime? ScheduledStart, DateTime? ScheduledEnd);

public record StandingRowDto(int TeamId, string TeamName, int Played, int Wins, int Losses, int SetsFor, int SetsAgainst,
    int GamesFor, int GamesAgainst, int Points);

public record TournamentDetailDto(TournamentCardDto Card, string? Description, string? CancelReason, int? MyTeamId,
    bool CanManage, List<TournamentTeamDto> Teams, List<TournamentMatchDto> Matches, List<StandingRowDto> Standings);
