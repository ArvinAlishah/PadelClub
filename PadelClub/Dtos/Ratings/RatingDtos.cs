using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public sealed class SubmitRatingDto
{
    public int RatedPlayerProfileId { get; set; }
    [Range(1, 5)] public int Score { get; set; }
    public RatingTags Tags { get; set; }
    [MaxLength(1000)] public string? Comment { get; set; }
}

public record RatablePlayerDto(int PlayerProfileId, string Name, string? AvatarUrl, int? MyScore, RatingTags? MyTags,
    string? MyComment);

// وضعیت امتیازدهی یک مچ برای بازیکن جاری
public record MatchRatingStateDto(bool CanRate, string? Reason, DateTime? OpensAt, DateTime? ClosesAt,
    List<RatablePlayerDto> Players);

public record PlayerCardDto(int PlayerProfileId, string Name, string? AvatarUrl, PlayerSkillLevel? SkillLevel,
    double RatingAverage, int RatingCount, int MatchesPlayed, Dictionary<string, int> TagCounts);
