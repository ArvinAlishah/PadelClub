using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

[Route("api/clubs/{clubId:int}/storefront")]
[Route("api/clubs/{clubId:int}/booth")]
[AllowAnonymous]
public class ClubStorefrontController(ClubStorefrontService storefront) : AppControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ClubStorefrontDto>> Get(int clubId, [FromQuery] DateTime? date, CancellationToken ct)
        => Respond(await storefront.GetAsync(clubId, ViewerUserId, IsAdmin, ct, date));
}
