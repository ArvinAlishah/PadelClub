using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace PadelClub.Dtos;

public record SportAttributeDto(string Key, string Label, string Type, IReadOnlyList<string> AllowedValues);
public record SportSchemaDto(int Id, string Name, string Slug, string? IconUrl, IReadOnlyList<SportAttributeDto> Attributes);
public record SportPreferenceDto(int SportId, string Name, string Slug, PlayerSkillLevel? SkillLevel, Dictionary<string, string> Attributes);
public record SportPreferenceInput([property: Range(1, int.MaxValue)] int SportId, PlayerSkillLevel? SkillLevel, Dictionary<string, JsonElement>? Attributes);
public record UpdateSportsDto([property: Required, MaxLength(50)] List<SportPreferenceInput> Sports);
public record HubOverviewDto(int UserId, int ProfileId, string DisplayName, string? Username, string? AvatarUrl,
    string? Bio, bool IsCoach, string? City, string? Province, DateTime JoinedAt, int FollowersCount,
    int FollowingCount, int MatchesCount, int WinsCount, double? WinRate, List<SportPreferenceDto> Sports,
    decimal WalletBalance, int NotificationsCount, List<string> UnavailableModules);
public record HubMatchDto(int Id, string Title, MatchStatus Status, DateTime? StartAt, int? SportId);
public record HubActivityDto(int Id, int TournamentId, string TournamentName, string? TeamName,
    TournamentTeamStatus Status, DateTime CreatedAt);
public record ProfileHeaderSummaryDto(int ProfileId, int UserId, string DisplayName, string? Username,
    string? City, string? AvatarUrl, bool IsPrivate, int BookingsCount, int ActivitiesCount, int FriendsCount);
