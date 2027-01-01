using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

// امتیازدهی بازیکنان به هم‌بازی‌ها بعد از شروع و پایان مچ
[Route("api/matches/{matchId:int}/ratings")]
public class MatchRatingsController(MatchRatingService ratings, PlayerProfileService players) : AppControllerBase
{
    [HttpGet]
    public async Task<ActionResult<MatchRatingStateDto>> State(int matchId, CancellationToken ct)
        => Respond(await ratings.GetStateAsync(matchId, await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), ct));

    [HttpPost]
    public async Task<IActionResult> Submit(int matchId, SubmitRatingDto dto, CancellationToken ct)
        => Respond(await ratings.SubmitAsync(matchId, await players.GetOrCreateProfileIdAsync(CurrentUserId, ct), dto, ct));
}
