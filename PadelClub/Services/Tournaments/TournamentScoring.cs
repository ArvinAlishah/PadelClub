using System.Text.Json;

namespace PadelClub.Services;

// قوانین نتیجه و رده‌بندی؛ کلاس خالص و مستقل از دیتابیس
public static class TournamentScoring
{
    public const int WinPoints = 3;

    public static List<SetScoreDto> ParseSets(string? json)
        => string.IsNullOrWhiteSpace(json) ? new List<SetScoreDto>() : JsonSerializer.Deserialize<List<SetScoreDto>>(json) ?? new List<SetScoreDto>();

    public static string Serialize(IEnumerable<SetScoreDto> sets) => JsonSerializer.Serialize(sets);

    // بهترین از ۳ ست: ۲ یا ۳ ست و برنده ۲ ست می‌برد
    public static (bool Ok, string? Error, int Team1Sets, int Team2Sets) Evaluate(IReadOnlyList<SetScoreDto> sets)
    {
        if (sets.Count is < 2 or > 3) return (false, "تعداد ست‌ها باید ۲ یا ۳ باشد", 0, 0);

        int a = 0, b = 0;
        foreach (var s in sets)
        {
            if (a == 2 || b == 2) return (false, "بعد از مشخص‌شدن برنده نباید ست دیگری ثبت شود", 0, 0);
            if (!IsValidSet(s.Team1, s.Team2)) return (false, "نتیجه‌ی یکی از ست‌ها معتبر نیست", 0, 0);
            if (s.Team1 > s.Team2) a++; else b++;
        }
        if (a != 2 && b != 2) return (false, "بازی باید با بردن ۲ ست تمام شود", 0, 0);
        return (true, null, a, b);
    }

    // ۶ با حداکثر ۴، یا ۷-۵ و ۷-۶ (تای‌برک)
    private static bool IsValidSet(int x, int y)
    {
        var hi = Math.Max(x, y);
        var lo = Math.Min(x, y);
        return (hi == 6 && lo <= 4) || (hi == 7 && (lo == 5 || lo == 6));
    }

    // امتیاز، اختلاف ست، اختلاف گیم
    public static List<StandingRowDto> Standings(IReadOnlyDictionary<int, string> teamNames, IEnumerable<TournamentMatch> matches)
    {
        var rows = teamNames.ToDictionary(t => t.Key, t => new int[8]);   // played, wins, losses, setsFor, setsAgainst, gamesFor, gamesAgainst, points

        foreach (var m in matches.Where(x => x.Status is TournamentMatchStatus.Completed or TournamentMatchStatus.Walkover
                                              && x.Team1Id is not null && x.Team2Id is not null && x.WinnerTeamId is not null))
        {
            var t1 = m.Team1Id!.Value;
            var t2 = m.Team2Id!.Value;
            if (!rows.ContainsKey(t1) || !rows.ContainsKey(t2)) continue;

            var games1 = ParseSets(m.SetScoresJson).Sum(s => s.Team1);
            var games2 = ParseSets(m.SetScoresJson).Sum(s => s.Team2);

            Add(rows[t1], m.Team1Sets, m.Team2Sets, games1, games2, m.WinnerTeamId == t1);
            Add(rows[t2], m.Team2Sets, m.Team1Sets, games2, games1, m.WinnerTeamId == t2);
        }

        return rows.Select(r => new StandingRowDto(r.Key, teamNames[r.Key], r.Value[0], r.Value[1], r.Value[2],
                r.Value[3], r.Value[4], r.Value[5], r.Value[6], r.Value[7]))
            .OrderByDescending(r => r.Points)
            .ThenByDescending(r => r.SetsFor - r.SetsAgainst)
            .ThenByDescending(r => r.GamesFor - r.GamesAgainst)
            .ThenBy(r => r.TeamId)
            .ToList();
    }

    private static void Add(int[] row, int setsFor, int setsAgainst, int gamesFor, int gamesAgainst, bool won)
    {
        row[0]++;
        if (won) { row[1]++; row[7] += WinPoints; } else row[2]++;
        row[3] += setsFor; row[4] += setsAgainst; row[5] += gamesFor; row[6] += gamesAgainst;
    }
}
