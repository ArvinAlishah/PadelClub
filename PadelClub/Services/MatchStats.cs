using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Enums;

namespace PadelClub.Services;

public static class MatchStats
{
    public record RecentResultDto(int MatchId, string? Title, DateTime PlayedAt, bool Won, string Score);
    public record StatsDto(int Played, int Wins, int Losses, double? WinRate, int Streak, List<RecentResultDto> Recent);

    // آمار تجمعی بازیکن از نتایج ثبت‌شده و غیرباطل؛ Streak مثبت یعنی برد پیاپی
    public static async Task<StatsDto> BuildAsync(AppDbContext db, int playerProfileId, CancellationToken ct, int? sportId = null)
    {
        var query = db.MatchResults.AsNoTracking()
            .Where(r => !r.IsVoided && r.Players.Any(p => p.PlayerProfileId == playerProfileId));
        if (sportId.HasValue)
            query = query.Where(r => r.Match.CourtBooking != null && r.Match.CourtBooking.CourtTimeSlot.Court.SportId == sportId);
        var played = await query.CountAsync(ct);
        var wins = await query.CountAsync(r => r.Players.Any(p => p.PlayerProfileId == playerProfileId && p.IsWinner), ct);
        var results = await query
            .OrderByDescending(r => r.RecordedAt)
            .ThenByDescending(r => r.Id)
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

        var losses = played - wins;

        var streak = 0;
        foreach (var r in mine)
        {
            if (streak > 0 && !r.Won || streak < 0 && r.Won) break;
            streak += r.Won ? 1 : -1;
        }

        var recent = mine.Take(10)
            .Select(r => new RecentResultDto(r.MatchId, null, r.RecordedAt, r.Won, r.Score))
            .ToList();

        return new StatsDto(played, wins, losses, played == 0 ? null : Math.Round(wins * 100.0 / played, 1), streak, recent);
    }
}
