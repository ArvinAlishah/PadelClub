using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Cryptography;
using System.Text;

namespace PadelClub.Dtos;

public record ShareDto(int ParticipantId, int PlayerProfileId, string Name, bool IsCreator, decimal? ShareAmount, decimal PaidAmount);

public sealed class ShareItemDto
{
    public int ParticipantId { get; set; }
    [Range(0, 1_000_000_000)] public decimal Amount { get; set; }
}

public sealed class SharesUpdateDto
{
    [Required] public List<ShareItemDto> Shares { get; set; } = new();
}

// تقسیم هزینه مچ؛ فقط برای مچ‌هایی که زمینشان با پرداخت تقسیمی رزرو شده

public sealed class MatchRuleDto
{
    public int? MinAge { get; set; }
    public int? MaxAge { get; set; }
    public GenderEnum? RequiredGender { get; set; }
    public PlayerSkillLevel? MinSkillLevel { get; set; }
    public PlayerSkillLevel? MaxSkillLevel { get; set; }
    [MaxLength(1000)] public string? Description { get; set; }
}

public sealed class MatchUpsertDto
{
    [Required, MaxLength(200)] public string Title { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }

    public MatchVisibility Visibility { get; set; } = MatchVisibility.Public;
    public MatchJoinMode JoinMode { get; set; } = MatchJoinMode.Automatic;
    public MatchUnfilledPolicy UnfilledPolicy { get; set; } = MatchUnfilledPolicy.Cancel;
    public MatchCostSplitType CostSplitType { get; set; } = MatchCostSplitType.Equal;

    [Range(0, 1_000_000_000)] public decimal TotalCost { get; set; }

    // تعداد بازیکنی که سازنده هنوز لازم دارد
    [Range(1, 3)] public int RequiredPlayersCount { get; set; } = 3;
    [Range(2, 4)] public int MinPlayers { get; set; } = 2;
    [Range(2, 4)] public int MaxPlayers { get; set; } = 4;

    public DateTime? RegistrationDeadline { get; set; }
    public DateTime? PaymentDeadline { get; set; }
    public DateTime? PreferredStartAt { get; set; }
    public DateTime? PreferredEndAt { get; set; }

    public int? CityId { get; set; }
    public int? ClubId { get; set; }

    public MatchRuleDto? Rule { get; set; }
}

public sealed class MatchSearchQuery
{
    public int? CityId { get; set; }
    public int? ClubId { get; set; }
    public PlayerSkillLevel? SkillLevel { get; set; }
    public GenderEnum? Gender { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public bool OnlyWithFreeSpots { get; set; } = true;
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class InviteCreateDto
{
    // خالی = لینک عمومی؛ پر = دعوت مستقیم یک دوست
    public int? InvitedPlayerProfileId { get; set; }
    public DateTime? ExpiresAt { get; set; }
    [Range(1, 100)] public int? MaxUses { get; set; }
}

public sealed class InviteJoinDto
{
    [Required] public string Token { get; set; } = null!;
}

public sealed class ParticipantRespondDto
{
    public bool Accept { get; set; }
    [MaxLength(1000)] public string? Reason { get; set; }
}

public record MatchListItemDto(int Id, string Title, int? CityId, int? ClubId, DateTime? PreferredStartAt,
    DateTime? PreferredEndAt, int Capacity, int AcceptedCount, decimal TotalCost, MatchCostSplitType CostSplitType,
    MatchJoinMode JoinMode, string CreatorName, PlayerSkillLevel? MinSkillLevel, PlayerSkillLevel? MaxSkillLevel,
    GenderEnum? RequiredGender);

public record MatchParticipantDto(int Id, int PlayerProfileId, string Name, string? AvatarUrl,
    MatchParticipantStatus Status, DateTime JoinedAt);

public record MatchDetailDto(int Id, string Title, string? Description, MatchVisibility Visibility,
    MatchJoinMode JoinMode, MatchUnfilledPolicy UnfilledPolicy, MatchCostSplitType CostSplitType, decimal TotalCost,
    int RequiredPlayersCount, int MinPlayers, int MaxPlayers, int Capacity, MatchStatus Status,
    DateTime? RegistrationDeadline, DateTime? PaymentDeadline, DateTime? PreferredStartAt, DateTime? PreferredEndAt,
    int? CityId, int? ClubId, int CreatorPlayerProfileId, MatchRuleDto? Rule, List<MatchParticipantDto> Participants);
