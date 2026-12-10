using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public sealed class SetScoreInputDto
{
    [Range(0, 20)] public int TeamA { get; set; }
    [Range(0, 20)] public int TeamB { get; set; }
}

// تیم‌ها با شناسه‌ی پروفایل بازیکن مشخص می‌شوند؛ ۱ نفر در هر تیم (تک‌نفره) یا ۲ نفر (دونفره)
public sealed class MatchResultUpsertDto
{
    [Required, MinLength(1), MaxLength(2)] public List<int> TeamA { get; set; } = new();
    [Required, MinLength(1), MaxLength(2)] public List<int> TeamB { get; set; } = new();
    [Required, MinLength(1), MaxLength(3)] public List<SetScoreInputDto> Sets { get; set; } = new();
}

public record MatchSetScoreDto(int TeamA, int TeamB);

public record ResultPlayerDto(int PlayerProfileId, string Name, string? AvatarUrl, MatchTeam Team, bool IsWinner);

public record PlayedMatchResultDto(
    int MatchId, MatchTeam WinnerTeam, List<ResultPlayerDto> Players, List<MatchSetScoreDto> Sets,
    DateTime RecordedAt, bool CanEdit, DateTime? EditableUntil);

// وضعیت ثبت نتیجه برای مچ: آیا همین کاربر می‌تواند ثبت کند و بازیکنان قابل انتخاب چه کسانی‌اند
public record MatchResultStateDto(
    bool CanRecord, string? Reason, DateTime? EditableUntil, List<ResultPlayerDto> Candidates, PlayedMatchResultDto? Result);

public record RecentResultDto(int MatchId, string? Title, DateTime PlayedAt, bool Won, string Score);

public record PlayerStatsDto(int Played, int Wins, int Losses, double WinRate, int Streak, List<RecentResultDto> Recent);
