using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Controllers;

[Route("api/admin/matches")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.SuperAdmin}")]
public class AdminMatchesController : ApiControllerBase
{
    public record VoidResultDto(string? Reason);

    private readonly TimeProvider _time;

    public AdminMatchesController(AppDbContext db, TimeProvider time) : base(db) => _time = time;

    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminMatchRowDto>>> List(
        [FromQuery] int? status = null,
        [FromQuery] bool? active = null,
        [FromQuery] string? q = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = Db.Matches.AsNoTracking();
        if (status is not null) query = query.Where(m => (int)m.Status == status);
        if (active is not null) query = query.Where(m => m.IsActive == active);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(m =>
                m.Title.Contains(term)
                || m.CreatorPlayerProfile.User.Name.Contains(term)
                || m.CreatorPlayerProfile.User.LastName.Contains(term)
                || m.CreatorPlayerProfile.User.Mobile.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var rows = await LoadRowsAsync(query
            .OrderByDescending(m => m.Id)
            .Skip((p - 1) * size).Take(size), ct);

        return new PagedResult<AdminMatchRowDto>(rows, total, p, size);
    }

    [HttpGet("{matchId:int}")]
    public async Task<ActionResult<AdminMatchDetailDto>> Get(int matchId, CancellationToken ct)
    {
        var rows = await LoadRowsAsync(Db.Matches.AsNoTracking().Where(m => m.Id == matchId), ct);
        var row = rows.FirstOrDefault();
        if (row is null) return Error(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");

        var participants = await Db.MatchParticipants.AsNoTracking()
            .Where(p => p.MatchId == matchId && p.IsActive)
            .OrderBy(p => p.JoinedAt).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.PlayerProfileId,
                FirstName = p.PlayerProfile.User.Name,
                LastName = p.PlayerProfile.User.LastName,
                p.Status,
                p.ShareAmount
            })
            .ToListAsync(ct);

        var participantDtos = participants.Select(p => new AdminParticipantDto(
            p.PlayerProfileId, $"{p.FirstName} {p.LastName}".Trim(), (int)p.Status, p.ShareAmount)).ToList();

        var resultEntity = await Db.MatchResults.AsNoTracking()
            .Where(r => r.MatchId == matchId && r.IsActive)
            .OrderByDescending(r => r.RecordedAt).ThenByDescending(r => r.Id)
            .FirstOrDefaultAsync(ct);

        AdminMatchResultDto? result = null;
        if (resultEntity is not null)
        {
            var players = await Db.MatchResultPlayers.AsNoTracking()
                .Where(p => p.MatchResultId == resultEntity.Id && p.IsActive)
                .Select(p => new
                {
                    p.PlayerProfileId,
                    FirstName = p.PlayerProfile.User.Name,
                    LastName = p.PlayerProfile.User.LastName,
                    p.Team,
                    p.IsWinner
                })
                .ToListAsync(ct);
            var sets = await Db.MatchResultSets.AsNoTracking()
                .Where(s => s.MatchResultId == resultEntity.Id && s.IsActive)
                .OrderBy(s => s.SortOrder).ThenBy(s => s.Id)
                .Select(s => new AdminMatchResultSetDto(s.TeamA, s.TeamB))
                .ToListAsync(ct);

            result = new AdminMatchResultDto(
                resultEntity.MatchId,
                resultEntity.WinnerTeam,
                resultEntity.RecordedAt,
                players.Select(p => new AdminMatchResultPlayerDto(
                    p.PlayerProfileId, $"{p.FirstName} {p.LastName}".Trim(), p.Team, p.IsWinner)).ToList(),
                sets);
        }

        return new AdminMatchDetailDto(row, participantDtos, result, resultEntity?.IsVoided ?? false);
    }

    [HttpPost("{matchId:int}/activate")]
    public Task<IActionResult> Activate(int matchId, ReasonDto? dto, CancellationToken ct)
        => SetActiveAsync(matchId, true, dto, ct);

    [HttpPost("{matchId:int}/deactivate")]
    public Task<IActionResult> Deactivate(int matchId, ReasonDto? dto, CancellationToken ct)
        => SetActiveAsync(matchId, false, dto, ct);

    [HttpPost("{matchId:int}/result/void")]
    public async Task<IActionResult> Void(int matchId, [FromBody] VoidResultDto? dto, CancellationToken ct)
    {
        var reason = dto?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return Error(400, "REASON_REQUIRED", "دلیل این اقدام را وارد کنید");

        var result = await Db.MatchResults.FirstOrDefaultAsync(r => r.MatchId == matchId, ct);
        if (result is null)
            return Error(404, "RESULT_NOT_FOUND", "نتیجه‌ای برای باطل کردن نیست");
        if (result.IsVoided)
            return Error(409, "ALREADY_VOIDED", "این نتیجه قبلاً باطل شده است");

        var now = _time.GetUtcNow().UtcDateTime;
        result.IsVoided = true;
        result.VoidReason = reason;
        result.VoidedAt = now;
        result.VoidedByUserId = CurrentUserId;

        Db.AuditLogs.Add(AuditLogFactory.Create(
            CurrentUserId, "match.result.void", "MatchResult", result.Id.ToString(),
            AuditLogFactory.Json(new { isVoided = false }),
            AuditLogFactory.Json(new { isVoided = true, reason }),
            HttpContext, _time));

        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{matchId:int}/result/restore")]
    public async Task<IActionResult> Restore(int matchId, ReasonDto? dto, CancellationToken ct)
    {
        var reason = dto?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return Error(400, "REASON_REQUIRED", "دلیل این اقدام را وارد کنید");

        var result = await Db.MatchResults.FirstOrDefaultAsync(r => r.MatchId == matchId, ct);
        if (result is null)
            return Error(404, "RESULT_NOT_FOUND", "نتیجه‌ای برای بازیابی نیست");
        if (!result.IsVoided)
            return Error(409, "NOT_VOIDED", "این نتیجه باطل نشده است");

        result.IsVoided = false;
        result.VoidReason = null;
        result.VoidedAt = null;
        result.VoidedByUserId = null;

        Db.AuditLogs.Add(AuditLogFactory.Create(
            CurrentUserId, "match.result.restore", "MatchResult", result.Id.ToString(),
            AuditLogFactory.Json(new { isVoided = true }),
            AuditLogFactory.Json(new { isVoided = false, reason }),
            HttpContext, _time));

        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<IActionResult> SetActiveAsync(int matchId, bool active, ReasonDto? dto, CancellationToken ct)
    {
        var reason = dto?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return Error(400, "REASON_REQUIRED", "دلیل این اقدام را وارد کنید");
        if (reason.Length > 1000) return Error(400, "VALIDATION_ERROR", "دلیل بیش از حد طولانی است");

        var match = await Db.Matches.FirstOrDefaultAsync(m => m.Id == matchId, ct);
        if (match is null) return Error(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");
        if (match.IsActive == active)
            return Error(409, "INVALID_STATE", active ? "این مچ فعال است" : "این مچ غیرفعال است");

        var old = match.IsActive;
        match.IsActive = active;
        Db.AuditLogs.Add(AuditLogFactory.Create(
            CurrentUserId, active ? "match.activate" : "match.deactivate", "Match", matchId.ToString(),
            AuditLogFactory.Json(new { isActive = old }),
            AuditLogFactory.Json(new { isActive = active, reason }),
            HttpContext, _time));

        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<List<AdminMatchRowDto>> LoadRowsAsync(IQueryable<Match> query, CancellationToken ct)
    {
        var rows = await query
            .Select(m => new
            {
                m.Id,
                m.Title,
                CreatorFirstName = m.CreatorPlayerProfile.User.Name,
                CreatorLastName = m.CreatorPlayerProfile.User.LastName,
                m.Status,
                m.IsActive,
                AcceptedCount = m.Participants.Count(p =>
                    p.IsActive && p.Status == Enums.MatchParticipantStatus.Accepted),
                m.MaxPlayers,
                HasResult = Db.MatchResults.Any(r => r.MatchId == m.Id && r.IsActive),
                StartAt = m.CourtBooking != null
                    ? (DateTime?)m.CourtBooking.CourtTimeSlot.StartTime
                    : m.PreferredStartAt,
                BookingClubName = m.CourtBooking != null ? m.CourtBooking.CourtTimeSlot.Court.Club.Name : null,
                MatchClubName = m.Club != null ? m.Club.Name : null
            })
            .ToListAsync(ct);

        return rows.Select(m => new AdminMatchRowDto(
            m.Id, m.Title, $"{m.CreatorFirstName} {m.CreatorLastName}".Trim(), (int)m.Status, m.IsActive,
            m.AcceptedCount, m.MaxPlayers, m.HasResult, m.StartAt, m.BookingClubName ?? m.MatchClubName)).ToList();
    }
}
