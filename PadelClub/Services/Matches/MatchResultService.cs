using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// ثبت نتیجه‌ی مچ (برد/باخت). اختیاری است و فقط سازنده می‌تواند ثبت کند.
// فقط برای مچ‌هایی که زمین تأییدشده داشته‌اند و زمانشان شروع شده؛ تا ۷ روز بعد از پایان قابل ثبت و ویرایش است
public class MatchResultService(AppDbContext db, TimeProvider time)
{
    public const int WindowDaysAfterEnd = MatchRatingService.WindowDaysAfterEnd;
    private const int MaxSets = 3;

    private static readonly CourtBookingStatus[] LiveBookings =
        { CourtBookingStatus.Confirmed, CourtBookingStatus.CheckedIn, CourtBookingStatus.Completed };

    private sealed record Window(int CreatorId, bool BookingLive, DateTime? Start, DateTime? End, List<int> AcceptedIds);

    public async Task<ServiceResult<MatchResultStateDto>> GetStateAsync(int matchId, int profileId, CancellationToken ct)
    {
        var window = await LoadWindowAsync(matchId, ct);
        if (window is null) return ServiceResult<MatchResultStateDto>.Fail(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");
        if (!window.AcceptedIds.Contains(profileId))
            return ServiceResult<MatchResultStateDto>.Fail(403, "NOT_A_PARTICIPANT", "شما در این بازی شرکت نداشته‌اید");

        var now = time.GetUtcNow().UtcDateTime;
        var (can, reason, until) = Evaluate(window, profileId, now);

        var existing = await LoadResultAsync(matchId, ct);
        var candidates = await ProfilesAsync(window.AcceptedIds, ct);
        var result = existing is { IsActive: true } ? ToDto(existing, candidates, can, until) : null;

        return ServiceResult<MatchResultStateDto>.Success(new MatchResultStateDto(
            can && existing is not { IsActive: false },
            existing is { IsActive: false } ? "نتیجه‌ی این بازی توسط پشتیبانی باطل شده است" : reason,
            until,
            candidates.Select(c => new ResultPlayerDto(c.Id, c.Name, c.Avatar, MatchTeam.TeamA, false)).ToList(),
            result));
    }

    public async Task<ServiceResult<PlayedMatchResultDto>> SaveAsync(int matchId, int profileId, MatchResultUpsertDto dto, CancellationToken ct)
    {
        var window = await LoadWindowAsync(matchId, ct);
        if (window is null) return ServiceResult<PlayedMatchResultDto>.Fail(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");

        var (can, reason, until) = Evaluate(window, profileId, time.GetUtcNow().UtcDateTime);
        if (!can)
            return ServiceResult<PlayedMatchResultDto>.Fail(window.CreatorId != profileId ? 403 : 409, "RESULT_NOT_ALLOWED", reason ?? "ثبت نتیجه ممکن نیست");

        var teamsError = ValidateTeams(dto, window.AcceptedIds);
        if (teamsError is not null) return ServiceResult<PlayedMatchResultDto>.Fail(400, "INVALID_TEAMS", teamsError);

        var (winner, setsError) = ValidateSets(dto.Sets);
        if (setsError is not null) return ServiceResult<PlayedMatchResultDto>.Fail(400, "INVALID_SETS", setsError);

        var result = await db.MatchResults.Include(r => r.Sets).Include(r => r.Players)
            .FirstOrDefaultAsync(r => r.MatchId == matchId, ct);
        if (result is { IsActive: false })
            return ServiceResult<PlayedMatchResultDto>.Fail(409, "RESULT_VOIDED", "نتیجه‌ی این بازی توسط پشتیبانی باطل شده و قابل ثبت دوباره نیست");

        var now = time.GetUtcNow().UtcDateTime;
        if (result is null)
        {
            result = new MatchResult { MatchId = matchId, RecordedByPlayerProfileId = profileId, RecordedAt = now };
            db.MatchResults.Add(result);
        }
        else
        {
            // ویرایش: ردیف‌های قبلی کامل جایگزین می‌شوند
            db.MatchResultSets.RemoveRange(result.Sets);
            db.MatchResultPlayers.RemoveRange(result.Players);
            result.Sets = new();
            result.Players = new();
            result.UpdatedAt = now;
        }

        result.WinnerTeam = winner;
        for (var i = 0; i < dto.Sets.Count; i++)
            result.Sets.Add(new MatchResultSet { SetNumber = i + 1, TeamAGames = dto.Sets[i].TeamA, TeamBGames = dto.Sets[i].TeamB });
        foreach (var id in dto.TeamA)
            result.Players.Add(new MatchResultPlayer { PlayerProfileId = id, Team = MatchTeam.TeamA, IsWinner = winner == MatchTeam.TeamA });
        foreach (var id in dto.TeamB)
            result.Players.Add(new MatchResultPlayer { PlayerProfileId = id, Team = MatchTeam.TeamB, IsWinner = winner == MatchTeam.TeamB });

        await db.SaveChangesAsync(ct);

        var profiles = await ProfilesAsync(window.AcceptedIds, ct);
        return ServiceResult<PlayedMatchResultDto>.Success(ToDto(result, profiles, true, until));
    }

    // حذف نتیجه (مثلاً اشتباه ثبت شده). آمار بازیکنان خودکار اصلاح می‌شود
    public async Task<ServiceResult<bool>> DeleteAsync(int matchId, int profileId, CancellationToken ct)
    {
        var window = await LoadWindowAsync(matchId, ct);
        if (window is null) return ServiceResult.Fail(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");
        if (window.CreatorId != profileId) return ServiceResult.Fail(403, "ONLY_CREATOR", "فقط سازنده‌ی بازی می‌تواند نتیجه را حذف کند");

        var result = await db.MatchResults.FirstOrDefaultAsync(r => r.MatchId == matchId, ct);
        if (result is null) return ServiceResult.Fail(404, "RESULT_NOT_FOUND", "نتیجه‌ای ثبت نشده است");
        if (!result.IsActive) return ServiceResult.Fail(409, "RESULT_VOIDED", "نتیجه توسط پشتیبانی باطل شده است");

        var (_, _, until) = Evaluate(window, profileId, time.GetUtcNow().UtcDateTime);
        if (until is not null && time.GetUtcNow().UtcDateTime > until)
            return ServiceResult.Fail(409, "EDIT_WINDOW_CLOSED", "مهلت تغییر نتیجه تمام شده است");

        db.MatchResults.Remove(result);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    public async Task<PlayerStatsDto> GetStatsAsync(int profileId, CancellationToken ct)
    {
        var mine = db.MatchResultPlayers.AsNoTracking()
            .Where(p => p.PlayerProfileId == profileId && p.MatchResult.IsActive);

        var played = await mine.CountAsync(ct);
        var wins = await mine.CountAsync(p => p.IsWinner, ct);

        var rows = await mine.OrderByDescending(p => p.MatchResult.RecordedAt).Take(30)
            .Select(p => new
            {
                p.IsWinner, p.Team, p.MatchResult.MatchId, p.MatchResult.Match.Title, p.MatchResult.RecordedAt,
                Sets = p.MatchResult.Sets.OrderBy(s => s.SetNumber).Select(s => new { s.TeamAGames, s.TeamBGames }).ToList()
            }).ToListAsync(ct);

        // رشته‌ی برد (مثبت) یا باخت (منفی) متوالی از آخرین بازی
        var streak = 0;
        foreach (var r in rows)
        {
            if (streak == 0) streak = r.IsWinner ? 1 : -1;
            else if ((streak > 0) == r.IsWinner) streak += streak > 0 ? 1 : -1;
            else break;
        }

        var recent = rows.Take(10).Select(r => new RecentResultDto(
            r.MatchId, r.Title, r.RecordedAt, r.IsWinner,
            // امتیاز از دید خود بازیکن نوشته می‌شود (گیم‌های تیم خودش اول)
            string.Join(" ، ", r.Sets.Select(s => r.Team == MatchTeam.TeamA ? $"{s.TeamAGames}-{s.TeamBGames}" : $"{s.TeamBGames}-{s.TeamAGames}"))
        )).ToList();

        var losses = played - wins;
        return new PlayerStatsDto(played, wins, losses, played == 0 ? 0 : Math.Round(wins * 100.0 / played, 1), streak, recent);
    }

    // ---------- کمکی‌ها ----------

    private sealed record Candidate(int Id, string Name, string? Avatar);

    private async Task<List<Candidate>> ProfilesAsync(List<int> ids, CancellationToken ct)
    {
        var rows = await db.PlayerProfiles.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, Name = p.User.Name + " " + p.User.LastName, p.AvatarUrl, p.ProfileImage }).ToListAsync(ct);
        return rows.Select(p => new Candidate(p.Id, p.Name, CardQueryService.Avatar(p.AvatarUrl, p.ProfileImage))).ToList();
    }

    private Task<MatchResult?> LoadResultAsync(int matchId, CancellationToken ct)
        => db.MatchResults.AsNoTracking().Include(r => r.Sets).Include(r => r.Players)
            .FirstOrDefaultAsync(r => r.MatchId == matchId, ct);

    private static PlayedMatchResultDto ToDto(MatchResult r, List<Candidate> profiles, bool canEdit, DateTime? until)
        => new(r.MatchId, r.WinnerTeam,
            r.Players.OrderBy(p => p.Team).Select(p =>
            {
                var c = profiles.FirstOrDefault(x => x.Id == p.PlayerProfileId);
                return new ResultPlayerDto(p.PlayerProfileId, c?.Name ?? "بازیکن", c?.Avatar, p.Team, p.IsWinner);
            }).ToList(),
            r.Sets.OrderBy(s => s.SetNumber).Select(s => new MatchSetScoreDto(s.TeamAGames, s.TeamBGames)).ToList(),
            r.RecordedAt, canEdit, until);

    private async Task<Window?> LoadWindowAsync(int matchId, CancellationToken ct)
    {
        var m = await db.Matches.AsNoTracking().Where(x => x.Id == matchId && x.IsActive)
            .Select(x => new
            {
                x.CreatorPlayerProfileId,
                Live = x.CourtBooking != null && LiveBookings.Contains(x.CourtBooking.Status),
                Start = x.CourtBooking != null ? (DateTime?)x.CourtBooking.CourtTimeSlot.StartTime : null,
                End = x.CourtBooking != null ? (DateTime?)x.CourtBooking.CourtTimeSlot.EndTime : null,
                Accepted = x.Participants.Where(p => p.Status == MatchParticipantStatus.Accepted).Select(p => p.PlayerProfileId).ToList(),
            }).FirstOrDefaultAsync(ct);
        return m is null ? null : new Window(m.CreatorPlayerProfileId, m.Live, m.Start, m.End, m.Accepted);
    }

    private static (bool Can, string? Reason, DateTime? Until) Evaluate(Window w, int profileId, DateTime now)
    {
        if (w.CreatorId != profileId) return (false, "فقط سازنده‌ی بازی می‌تواند نتیجه را ثبت کند", null);
        if (!w.BookingLive || w.Start is null || w.End is null)
            return (false, "ثبت نتیجه فقط برای بازی با زمین رزروشده ممکن است", null);
        if (w.AcceptedIds.Count < 2) return (false, "بازی هم‌بازی نداشته است", null);

        var until = w.End.Value.AddDays(WindowDaysAfterEnd);
        if (now < w.Start.Value) return (false, "ثبت نتیجه بعد از شروع بازی باز می‌شود", until);
        if (now > until) return (false, "مهلت ثبت نتیجه تمام شده است", until);
        return (true, null, until);
    }

    // دو تیم هم‌اندازه، بدون تکرار، فقط از بین بازیکنان پذیرفته‌شده‌ی همین مچ
    private static string? ValidateTeams(MatchResultUpsertDto dto, List<int> accepted)
    {
        if (dto.TeamA.Count != dto.TeamB.Count) return "تعداد بازیکنان دو تیم باید برابر باشد";
        var all = dto.TeamA.Concat(dto.TeamB).ToList();
        if (all.Distinct().Count() != all.Count) return "یک بازیکن نمی‌تواند در دو تیم یا دو بار باشد";
        if (all.Any(id => !accepted.Contains(id))) return "فقط بازیکنان همین بازی را می‌توان انتخاب کرد";
        return null;
    }

    // ست پدل: ۶ بازی با اختلاف دو (۶-۰ تا ۶-۴)، یا ۷-۵ و ۷-۶. برنده با بیشتر بودن تعداد ست‌ها تعیین می‌شود
    private static (MatchTeam Winner, string? Error) ValidateSets(List<SetScoreInputDto> sets)
    {
        if (sets.Count is < 1 or > MaxSets) return (default, $"تعداد ست‌ها باید بین ۱ تا {MaxSets} باشد");

        int a = 0, b = 0;
        for (var i = 0; i < sets.Count; i++)
        {
            var (x, y) = (sets[i].TeamA, sets[i].TeamB);
            var hi = Math.Max(x, y);
            var lo = Math.Min(x, y);
            var valid = (hi == 6 && lo <= 4) || (hi == 7 && lo is 5 or 6);
            if (!valid) return (default, $"امتیاز ست {i + 1} معتبر نیست (مثلاً ۶-۴، ۷-۵ یا ۷-۶)");

            // بعد از اینکه تیمی دو ست برد، ست دیگری نباید ثبت شود
            if (a == 2 || b == 2) return (default, "بعد از برد دو ست، ست دیگری نمی‌تواند ثبت شود");

            if (x > y) a++; else b++;
        }

        if (a == b) return (default, "نتیجه باید برنده داشته باشد");
        if (a < 2 && b < 2 && sets.Count > 1) return (default, "برنده باید دو ست ببرد");
        return (a > b ? MatchTeam.TeamA : MatchTeam.TeamB, null);
    }
}
