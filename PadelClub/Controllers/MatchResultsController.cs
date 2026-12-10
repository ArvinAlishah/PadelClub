using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

// ثبت نتیجه‌ی مچ توسط سازنده (اختیاری) و آمار برد/باخت بازیکن
[Route("api")]
public class MatchResultsController(MatchResultService results, PlayerProfileService players) : AppControllerBase
{
    [HttpGet("matches/{matchId:int}/result")]
    public async Task<ActionResult<MatchResultStateDto>> State(int matchId, CancellationToken ct)
        => Respond(await results.GetStateAsync(matchId, await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), ct));

    [HttpPut("matches/{matchId:int}/result")]
    public async Task<ActionResult<PlayedMatchResultDto>> Save(int matchId, MatchResultUpsertDto dto, CancellationToken ct)
        => Respond(await results.SaveAsync(matchId, await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), dto, ct));

    [HttpDelete("matches/{matchId:int}/result")]
    public async Task<IActionResult> Delete(int matchId, CancellationToken ct)
        => Respond(await results.DeleteAsync(matchId, await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), ct));

    [HttpGet("profile/stats")]
    public async Task<ActionResult<PlayerStatsDto>> Stats(CancellationToken ct)
        => await results.GetStatsAsync(await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), ct);
}
