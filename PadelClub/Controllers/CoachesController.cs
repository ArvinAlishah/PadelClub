using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

// مربیان؛ مربی زیرمجموعه‌ی پروفایل بازیکن است و تأیید نهایی با ادمین
[Route("api/coaches")]
public class CoachesController(CoachService coaches, PlayerProfileService players) : AppControllerBase
{
    [HttpGet, AllowAnonymous]
    public async Task<ActionResult<PagedResult<CoachCardDto>>> Search([FromQuery] CoachSearchQuery q, CancellationToken ct)
        => await coaches.SearchAsync(q, ct);

    [HttpGet("{id:int}"), AllowAnonymous]
    public async Task<ActionResult<CoachDetailDto>> Get(int id, CancellationToken ct)
    {
        int? profileId = ViewerUserId is int uid ? await players.FindProfileIdAsync(uid, ct) : null;
        return Respond(await coaches.GetAsync(id, profileId, ct));
    }

    // ---------- مربیِ خودم ----------
    [HttpGet("me")]
    public async Task<ActionResult<CoachMeDto>> Mine(CancellationToken ct)
    {
        var me = await coaches.GetMineAsync(CurrentUserId, ct);
        return me is null ? NotFound() : me;
    }

    [HttpPut("me")]
    public async Task<ActionResult<CoachMeDto>> UpsertMine(CoachUpsertDto dto, CancellationToken ct)
        => Respond(await coaches.UpsertMineAsync(CurrentUserId, dto, ct));

    [HttpGet("me/students")]
    public async Task<ActionResult<List<CoachStudentDto>>> Students(CancellationToken ct)
        => await coaches.StudentsAsync(CurrentUserId, ct);

    [HttpPost("me/slots")]
    public async Task<ActionResult<CoachSlotDto>> AddSlot(CoachSlotInputDto dto, CancellationToken ct)
        => Respond(await coaches.AddSlotAsync(CurrentUserId, dto, ct));

    [HttpDelete("me/slots/{slotId:int}")]
    public async Task<IActionResult> RemoveSlot(int slotId, CancellationToken ct)
        => Respond(await coaches.RemoveSlotAsync(CurrentUserId, slotId, ct));

    // ---------- بازیکن ----------
    [HttpPost("{id:int}/enroll")]
    public async Task<IActionResult> Enroll(int id, CancellationToken ct)
        => Respond(await coaches.EnrollAsync(id, await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), ct));

    [HttpDelete("{id:int}/enroll")]
    public async Task<IActionResult> Leave(int id, CancellationToken ct)
        => Respond(await coaches.LeaveAsync(id, await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), ct));

    [HttpPost("{id:int}/reviews")]
    public async Task<IActionResult> Review(int id, CoachReviewInputDto dto, CancellationToken ct)
        => Respond(await coaches.ReviewAsync(id, await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), dto, ct));

    [HttpPost("{id:int}/slots/{slotId:int}/reserve")]
    public async Task<IActionResult> Reserve(int id, int slotId, CancellationToken ct)
        => Respond(await coaches.ReserveSlotAsync(id, slotId, await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), ct));
}
