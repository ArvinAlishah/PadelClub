using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

[Route("api/players")]
[AllowAnonymous]
public class PlayersController(PlayerService players) : AppControllerBase
{
    [HttpGet("{playerProfileId:int}")]
    public async Task<ActionResult<PlayerCardDto>> Card(int playerProfileId, CancellationToken ct)
        => Respond(await players.GetCardAsync(playerProfileId, ct));
}
