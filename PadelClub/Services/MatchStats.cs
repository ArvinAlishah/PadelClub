using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Enums;

namespace PadelClub.Services;

public static class MatchStats
{
    public record RecentResultDto(int MatchId, string? Title, DateTime PlayedAt, bool Won, string Score);
    public record StatsDto(int Played, int Wins, int Losses, double WinRate, int Streak, List<RecentResultDto> Recent);

    // آمار تجمعی بازیکن از نتایج ثبت‌شده و غیرباطل؛ Streak مثبت یعنی برد پیاپی
    public static async Task<StatsDto> BuildAsync(AppDbContext db, int playerProfileId, CancellationToken ct)
    {
        var results = await db.MatchResults
            .AsNoTracking()
            .Where(r => !r.IsVoided)
            .OrderByDescending(r => r.RecordedAt)
            .Select(r => new
            {
                r.MatchId,
                r.WinnerTeam,
                r.RecordedAt,
                Played = r.Players.Any(p => p.PlayerProfileId == playerProfileId),
                Won = r.Players.Any(p => p.PlayerProfileId == playerProfileId && p.IsWinner),
                Score = r.Sets.OrderBy(s => s.SortOrder)
                    .Select(s => s.TeamA + "-" + s.TeamB)
                    .FirstOrDefault() ?? "",
            })
            .Take(100)
            .ToListAsync(ct);

        var mine = results.Where(r => r.Played).ToList();

        var wins = mine.Count(r => r.Won);
        var losses = mine.Count - wins;
        var played = mine.Count;

        var streak = 0;
        foreach (var r in mine)
        {
            if (r.Won) streak = streak >= 0 ? streak + 1 : 1;
            else streak = streak <= 0 ? streak - 1 : -1;
        }

        var recent = mine.Take(10)
            .Select(r => new RecentResultDto(r.MatchId, null, r.RecordedAt, r.Won, r.Score))
            .ToList();

        return new StatsDto(played, wins, losses, played == 0 ? 0 : Math.Round(wins * 100.0 / played, 1), streak, recent);
    }
}
