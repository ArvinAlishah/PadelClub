using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Controllers;

// پروفایل و هاب چندورزشه: نمای کلی مقاوم، اولویت‌های ورزشی و تب‌های مستقل.
// تب رزروها از api/bookings/mine (B8) و پروفایل عمومی از api/social/profiles استفاده می‌کنند.
[Route("api/profile")]
public class ProfileHubController(AppDbContext db, ProfileHubService hub, SportPreferenceService sports) : ApiControllerBase(db)
{
    [HttpGet("overview")]
    public async Task<ActionResult<HubOverviewDto>> Overview(CancellationToken ct)
    {
        var id = await GetOrCreateMyProfileIdAsync(ct);
        var dto = await hub.OverviewAsync(CurrentUserId, id, ct);
        return dto is null ? Error(404, "PROFILE_NOT_FOUND", "پروفایل یافت نشد") : dto;
    }

    [HttpGet("summary")]
    public async Task<ActionResult<ProfileHeaderSummaryDto>> Summary(CancellationToken ct)
    {
        var id = await GetOrCreateMyProfileIdAsync(ct);
        var dto = await hub.HeaderSummaryAsync(CurrentUserId, id, ct);
        return dto is null ? Error(404, "PROFILE_NOT_FOUND", "پروفایل یافت نشد") : dto;
    }

    [HttpGet("sports")]
    public async Task<ActionResult<List<SportPreferenceDto>>> Sports(CancellationToken ct)
        => await sports.GetAsync(await GetOrCreateMyProfileIdAsync(ct), ct);

    [HttpPut("sports")]
    public async Task<ActionResult<List<SportPreferenceDto>>> UpdateSports(UpdateSportsDto dto, CancellationToken ct)
        => Respond(await sports.ReplaceAsync(await GetOrCreateMyProfileIdAsync(ct), dto, ct));

    [AllowAnonymous]
    [HttpGet("~/api/sports/schema")]
    public async Task<ActionResult<List<SportSchemaDto>>> SportSchemas(CancellationToken ct)
        => await sports.SchemasAsync(ct);

    [HttpGet("matches")]
    public async Task<ActionResult<PagedResult<HubMatchDto>>> Matches([FromQuery] int? sportId,
        [FromQuery] MatchStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var id = await GetOrCreateMyProfileIdAsync(ct);
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 1, 50);
        var q = Db.Matches.AsNoTracking().Where(m => m.CreatorPlayerProfileId == id || m.Participants.Any(p => p.PlayerProfileId == id));
        if (status.HasValue) q = q.Where(m => m.Status == status);
        if (sportId.HasValue) q = q.Where(m => m.CourtBooking != null && m.CourtBooking.CourtTimeSlot.Court.SportId == sportId);
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(m => m.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(m => new HubMatchDto(m.Id, m.Title, m.Status, m.PreferredStartAt,
                m.CourtBooking == null ? null : m.CourtBooking.CourtTimeSlot.Court.SportId)).ToListAsync(ct);
        return new PagedResult<HubMatchDto>(items, total, page, pageSize);
    }

    [HttpGet("activities")]
    public async Task<ActionResult<PagedResult<HubActivityDto>>> Activities([FromQuery] int page = 1,
        [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var id = await GetOrCreateMyProfileIdAsync(ct);
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 1, 50);
        var q = Db.TournamentTeams.AsNoTracking().Where(t => t.Player1ProfileId == id || t.Player2ProfileId == id);
        var count = await q.CountAsync(ct);
        var items = await q.OrderByDescending(t => t.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(t => new HubActivityDto(t.Id, t.TournamentId, t.Tournament.Title, t.TeamName, t.Status, t.CreatedAt)).ToListAsync(ct);
        return new PagedResult<HubActivityDto>(items, count, page, pageSize);
    }
}
