using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

// بخش عمومی و بازیکن تورنمنت‌ها: جستجو، جزئیات، ثبت‌نام تیم، پاسخ به دعوت و انصراف
[Route("api/tournaments")]
public class TournamentsController(TournamentQueryService query, TournamentRegistrationService registration,
    PlayerProfileService players) : AppControllerBase
{
    [HttpGet, AllowAnonymous]
    public Task<PagedResult<TournamentCardDto>> Search([FromQuery] TournamentSearchQuery q, CancellationToken ct)
        => query.SearchAsync(q, ct);

    [HttpGet("mine")]
    public Task<List<TournamentCardDto>> Mine(CancellationToken ct) => query.MineAsync(CurrentUserId, ct);

    [HttpGet("{id:int}"), AllowAnonymous]
    public async Task<ActionResult<TournamentDetailDto>> Get(int id, CancellationToken ct)
        => Respond(await query.GetDetailAsync(id, ViewerUserId, IsAdmin, ct));

    [HttpPost("{id:int}/teams")]
    public async Task<ActionResult<int>> Register(int id, TeamRegisterDto dto, CancellationToken ct)
        => Respond(await registration.RegisterAsync(CurrentUserId, await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), id, dto, ct));

    [HttpPost("{id:int}/teams/{teamId:int}/respond")]
    public async Task<IActionResult> RespondToInvite(int id, int teamId, TeamRespondDto dto, CancellationToken ct)
        => Respond(await registration.RespondAsync(await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), id, teamId, dto.Accept, ct));

    [HttpDelete("{id:int}/teams/{teamId:int}")]
    public async Task<IActionResult> Withdraw(int id, int teamId, CancellationToken ct)
        => Respond(await registration.WithdrawAsync(await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), id, teamId, ct));
}
