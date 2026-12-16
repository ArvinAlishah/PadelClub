using Microsoft.AspNetCore.Mvc;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Enums;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/matches")]
public class MatchesController : ApiControllerBase
{
    private readonly MatchService _matches;

    public MatchesController(AppDbContext db, MatchService matches) : base(db) { _matches = matches; }

    // ---------- بازی‌های باز (فقط عمومی‌ها) ----------
    [HttpGet]
    public async Task<ActionResult<PagedResult<MatchListItemDto>>> Search([FromQuery] MatchSearchQuery q, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        return await _matches.SearchAsync(me, q, ct);
    }

    // ---------- بازی‌های من ----------
    [HttpGet("mine")]
    public async Task<List<MatchListItemDto>> Mine(CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        return await _matches.MineAsync(me, ct);
    }

    // ---------- جزئیات ----------
    [HttpGet("{id:int}")]
    public async Task<ActionResult<MatchDetailDto>> Get(int id, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var dto = await _matches.GetAsync(me, id, IsAdmin, ct);
        if (dto is null) return NotFound();
        return dto;
    }

    // ---------- ساخت ----------
    [HttpPost]
    public async Task<IActionResult> Create(MatchUpsertDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _matches.CreateAsync(me, dto, ct);
        if (!result.Ok) return Fail(result);
        return CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value);
    }

    // ---------- ویرایش (فقط سازنده) ----------
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, MatchUpsertDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _matches.UpdateAsync(me, id, dto, ct);
        return result.Ok ? NoContent() : Fail(result);
    }

    // ---------- لغو (فقط سازنده) ----------
    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _matches.CancelAsync(me, id, ct);
        return result.Ok ? NoContent() : Fail(result);
    }

    // ---------- پیوستن از جستجوی عمومی ----------
    [HttpPost("{id:int}/join")]
    public async Task<IActionResult> Join(int id, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _matches.JoinAsync(me, id, ct);
        if (!result.Ok) return Fail(result);
        return Ok(new { status = result.Value });
    }

    // ---------- ترک بازی ----------
    [HttpPost("{id:int}/leave")]
    public async Task<IActionResult> Leave(int id, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _matches.LeaveAsync(me, id, ct);
        return result.Ok ? NoContent() : Fail(result);
    }

    // ---------- پذیرش یا رد درخواست (فقط سازنده، برای JoinMode = ApprovalRequired) ----------
    [HttpPost("{id:int}/participants/{participantId:int}/respond")]
    public async Task<IActionResult> Respond(int id, int participantId, ParticipantRespondDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _matches.RespondAsync(me, id, participantId, dto, ct);
        return result.Ok ? NoContent() : Fail(result);
    }

    // ---------- لینک دعوت یا دعوت مستقیم دوست ----------
    [HttpPost("{id:int}/invites")]
    public async Task<IActionResult> CreateInvite(int id, InviteCreateDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _matches.CreateInviteAsync(me, id, dto, ct);
        if (!result.Ok) return Fail(result);
        return Ok(new { inviteId = result.Value.InviteId, token = result.Value.Token });
    }

    [HttpDelete("{id:int}/invites/{inviteId:int}")]
    public async Task<IActionResult> RevokeInvite(int id, int inviteId, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _matches.RevokeInviteAsync(me, id, inviteId, ct);
        return result.Ok ? NoContent() : Fail(result);
    }

    // ---------- پیوستن با لینک دعوت (بازی خصوصی هم می‌شود) ----------
    [HttpPost("invites/join")]
    public async Task<IActionResult> JoinByInvite(InviteJoinDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _matches.JoinByInviteAsync(me, dto, ct);
        if (!result.Ok) return Fail(result);
        return Ok(new { matchId = result.Value.MatchId, status = result.Value.Status });
    }

    private IActionResult Fail<T>(ServiceResult<T> result)
        => result.Status == 404 && result.Code == "NOT_FOUND"
            ? NotFound()
            : Error(result.Status, result.Code!, result.Message!);
}
