using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Enums;

namespace PadelClub.Controllers;

[Route("api/matches/{matchId:int}/result")]
public class MatchResultsController : ApiControllerBase
{
    // سقف زمانی ویرایش نتیجه پس از ثبت (ساعت)
    private const int EditWindowHours = 48;

    public record ResultPlayerDto(int PlayerProfileId, string Name, string? AvatarUrl, int Team, bool IsWinner);
    public record ResultSetDto(int TeamA, int TeamB);
    public record MatchResultDto(int MatchId, int WinnerTeam, List<ResultPlayerDto> Players,
        List<ResultSetDto> Sets, DateTime RecordedAt, bool CanEdit, DateTime? EditableUntil);
    public record ResultStateDto(bool CanRecord, string? Reason, DateTime? EditableUntil,
        List<ResultPlayerDto> Candidates, MatchResultDto? Result);
    public record SaveResultDto(int[] TeamA, int[] TeamB, List<ResultSetDto> Sets);

    public MatchResultsController(AppDbContext db) : base(db) { }

    [HttpGet]
    public async Task<IActionResult> Get(int matchId, CancellationToken ct)
    {
        var uid = CurrentUserId;

        var playerProfileId = await Db.PlayerProfiles
            .Where(p => p.UserId == uid)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(ct);

        if (playerProfileId is null)
            return Error(403, "NOT_PARTICIPANT", "فقط بازیکنان این مچ به نتیجه دسترسی دارند");

        var participant = await Db.MatchParticipants
            .AnyAsync(p => p.MatchId == matchId && p.PlayerProfileId == playerProfileId &&
                           p.Status == MatchParticipantStatus.Accepted, ct);

        // کاربری که در این بازی نبوده یا بازی هنوز رزرو ندارد، این بخش را نمی‌بیند
        if (!participant && !IsAdmin)
            return Error(404, "MATCH_NOT_FOUND", "این مچ پیدا نشد");

        var match = await Db.Matches
            .Where(m => m.Id == matchId)
            .Select(m => new { m.Id, m.Status })
            .FirstOrDefaultAsync(ct);

        if (match is null)
            return Error(404, "MATCH_NOT_FOUND", "این مچ پیدا نشد");

        var result = await Db.MatchResults
            .AsNoTracking()
            .Include(r => r.Players).ThenInclude(p => p.PlayerProfile).ThenInclude(pp => pp.User)
            .Include(r => r.Sets)
            .Where(r => r.MatchId == matchId)
            .FirstOrDefaultAsync(ct);

        var candidates = await Db.MatchParticipants
            .AsNoTracking()
            .Where(p => p.MatchId == matchId && p.Status == MatchParticipantStatus.Accepted)
            .Select(p => new ResultPlayerDto(p.PlayerProfileId, p.PlayerProfile.User.Name,
                p.PlayerProfile.AvatarUrl, 0, false))
            .ToListAsync(ct);

        var canRecord = match.Status == MatchStatus.Completed || participant;
        DateTime? editableUntil = result is null || result.IsVoided
            ? null
            : result.RecordedAt.AddHours(EditWindowHours);

        return Ok(new ResultStateDto(
            CanRecord: canRecord && (result is null || (!result.IsVoided && result.RecordedAt.AddHours(EditWindowHours) > DateTime.UtcNow)),
            Reason: canRecord ? null : "ثبت نتیجه فقط برای بازیکنان مچ باز است",
            EditableUntil: editableUntil,
            Candidates: candidates,
            Result: result is null || result.IsVoided ? null : ToDto(result)));
    }

    [HttpPut]
    public async Task<IActionResult> Save(int matchId, [FromBody] SaveResultDto dto, CancellationToken ct)
    {
        if (dto.TeamA is null || dto.TeamB is null)
            return Error(400, "PLAYERS_REQUIRED", "بازیکنان هر دو تیم را انتخاب کنید");
        if (dto.TeamA.Length != 2 || dto.TeamB.Length != 2)
            return Error(400, "TEAM_SIZE_INVALID", "هر تیم باید دقیقاً دو بازیکن داشته باشد");
        if (dto.TeamA.Distinct().Count() != 2 || dto.TeamB.Distinct().Count() != 2
            || dto.TeamA.Intersect(dto.TeamB).Any())
            return Error(400, "DUPLICATE_PLAYER", "یک بازیکن نمی‌تواند در هر دو تیم یا دو بار در یک تیم باشد");

        if (dto.Sets is null || dto.Sets.Count == 0)
            return Error(400, "SETS_REQUIRED", "دست‌کم امتیاز یک ست لازم است");
        if (dto.Sets.Count > 5)
            return Error(400, "TOO_MANY_SETS", "بیشترین تعداد ست ۵ است");
        if (dto.Sets.Any(s => s.TeamA < 0 || s.TeamB < 0))
            return Error(400, "INVALID_SET_SCORE", "امتیاز ست نمی‌تواند منفی باشد");
        if (dto.Sets.Any(s => s.TeamA == s.TeamB))
            return Error(400, "INVALID_SET_SCORE", "امتیاز دو تیم در یک ست نباید برابر باشد");

        var teamASetWins = dto.Sets.Count(s => s.TeamA > s.TeamB);
        var teamBSetWins = dto.Sets.Count(s => s.TeamB > s.TeamA);
        if (teamASetWins == teamBSetWins)
            return Error(400, "SETS_TIED", "یک تیم باید ست‌های بیشتری برده باشد");

        var uid = CurrentUserId;

        var playerProfileId = await Db.PlayerProfiles
            .Where(p => p.UserId == uid)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(ct);

        var isOrganizer = await Db.Matches
            .AnyAsync(m => m.Id == matchId && m.CreatorPlayerProfileId == playerProfileId, ct);

        if (!isOrganizer && !IsAdmin)
            return Error(403, "FORBIDDEN", "فقط سازنده‌ی مچ یا ادمین نتیجه را ثبت می‌کند");

        var match = await Db.Matches
            .Include(m => m.Participants)
            .FirstOrDefaultAsync(m => m.Id == matchId, ct);

        if (match is null)
            return Error(404, "MATCH_NOT_FOUND", "این مچ پیدا نشد");

        var acceptedIds = match.Participants
            .Where(p => p.Status == MatchParticipantStatus.Accepted)
            .Select(p => p.PlayerProfileId)
            .ToHashSet();

        // همه‌ی بازیکنان انتخابی باید بازیکن پذیرفته‌شده‌ی این مچ باشند
        var selectedIds = dto.TeamA.Concat(dto.TeamB).Distinct().ToList();
        if (selectedIds.Any(id => !acceptedIds.Contains(id)))
            return Error(400, "PLAYER_NOT_IN_MATCH", "بازیکن انتخاب‌شده عضو این مچ نیست");

        var winnerTeam = teamASetWins > teamBSetWins ? 1 : 2;

        var existing = await Db.MatchResults
            .Include(r => r.Players)
            .Include(r => r.Sets)
            .FirstOrDefaultAsync(r => r.MatchId == matchId, ct);

        if (existing is not null)
        {
            if (existing.IsVoided)
                return Error(409, "RESULT_VOIDED", "نتیجه‌ی باطل‌شده را باید ادمین بازیابی کند");
            if (existing.RecordedAt.AddHours(EditWindowHours) < DateTime.UtcNow && !IsAdmin)
                return Error(409, "EDIT_WINDOW_CLOSED", "مهلت ویرایش نتیجه تمام شده است");
        }

        if (existing is null)
        {
            existing = new MatchResult { MatchId = matchId, RecordedAt = DateTime.UtcNow };
            Db.MatchResults.Add(existing);
        }
        else
        {
            existing.RecordedAt = DateTime.UtcNow;
        }

        existing.WinnerTeam = winnerTeam;
        existing.IsVoided = false;

        existing.Players.Clear();
        existing.Players.AddRange(selectedIds.Select(id => new MatchResultPlayer
        {
            PlayerProfileId = id,
            Team = dto.TeamA.Contains(id) ? 1 : 2,
            IsWinner = (dto.TeamA.Contains(id) && winnerTeam == 1) || (dto.TeamB.Contains(id) && winnerTeam == 2),
        }));

        existing.Sets.Clear();
        existing.Sets.AddRange(dto.Sets
            .Select((s, i) => new MatchResultSet { SortOrder = i, TeamA = s.TeamA, TeamB = s.TeamB }));

        await Db.SaveChangesAsync(ct);

        var saved = await Db.MatchResults
            .AsNoTracking()
            .Include(r => r.Players).ThenInclude(p => p.PlayerProfile).ThenInclude(pp => pp.User)
            .Include(r => r.Sets)
            .FirstAsync(r => r.MatchId == matchId, ct);

        return Ok(ToDto(saved));
    }

    [HttpDelete]
    public async Task<IActionResult> Delete(int matchId, CancellationToken ct)
    {
        var uid = CurrentUserId;

        var playerProfileId = await Db.PlayerProfiles
            .Where(p => p.UserId == uid)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(ct);

        var isOrganizer = await Db.Matches
            .AnyAsync(m => m.Id == matchId && m.CreatorPlayerProfileId == playerProfileId, ct);

        if (!isOrganizer && !IsAdmin)
            return Error(403, "FORBIDDEN", "فقط سازنده‌ی مچ یا ادمین نتیجه را حذف می‌کند");

        var result = await Db.MatchResults.FirstOrDefaultAsync(r => r.MatchId == matchId, ct);
        if (result is null)
            return Error(404, "RESULT_NOT_FOUND", "نتیجه‌ای برای حذف نیست");
        if (result.RecordedAt.AddHours(EditWindowHours) < DateTime.UtcNow && !IsAdmin)
            return Error(409, "EDIT_WINDOW_CLOSED", "مهلت ویرایش نتیجه تمام شده است");

        Db.MatchResults.Remove(result);
        await Db.SaveChangesAsync(ct);

        return NoContent();
    }

    private static MatchResultDto ToDto(MatchResult r) => new(
        r.MatchId,
        r.WinnerTeam,
        r.Players.Select(p => new ResultPlayerDto(p.PlayerProfileId, p.PlayerProfile.User.Name,
            p.PlayerProfile.AvatarUrl, p.Team, p.IsWinner)).ToList(),
        r.Sets.OrderBy(s => s.SortOrder).Select(s => new ResultSetDto(s.TeamA, s.TeamB)).ToList(),
        r.RecordedAt,
        CanEdit: r.RecordedAt.AddHours(EditWindowHours) > DateTime.UtcNow,
        EditableUntil: r.RecordedAt.AddHours(EditWindowHours));
}
