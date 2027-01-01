namespace PadelClub.Dtos;

// کارت زمین برای صفحه اصلی و غرفه باشگاه
public record CourtCardDto(int Id, string Name, int ClubId, string ClubName, string CityName, string? ImageUrl,
    decimal HourlyRate, double AverageRating, int RatingCount, List<string> Features, bool IsFeatured,
    int SportId, string SportName, bool IsIndoor, int? AvailableSlotsCount = null);

// کارت باشگاه (غرفه)
public record ClubCardDto(int Id, string Name, string CityName, string? CoverImageUrl, double AverageRating,
    int RatingCount, int CourtsCount, decimal? MinHourlyRate, List<string> Tags, bool IsFeatured);

// کارت بازی باز
public record OpenMatchCardDto(int Id, string Title, DateTime? StartAt, DateTime? EndAt, int? CityId, string? CityName,
    int? ClubId, string? ClubName, int Capacity, int AcceptedCount, int FreeSpots, decimal? PricePerPlayer,
    MatchCostSplitType CostSplitType, PlayerSkillLevel? MinSkillLevel, PlayerSkillLevel? MaxSkillLevel,
    GenderEnum? RequiredGender, string CreatorName, string? CreatorAvatarUrl, double CreatorRating,
    List<string> ParticipantAvatars);

public record ReviewDto(string PlayerName, string? PlayerAvatarUrl, int Rating, string? Comment);

public record HomeDto(List<CourtCardDto> Courts, List<ClubCardDto> Clubs, List<OpenMatchCardDto> OpenMatches,
    List<TournamentCardDto> Tournaments);
