using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

[Route("api/clubs/{clubId:int}/storefront")]
[AllowAnonymous]
public class ClubStorefrontController(ClubStorefrontService storefront) : AppControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ClubStorefrontDto>> Get(int clubId, CancellationToken ct)
        => Respond(await storefront.GetAsync(clubId, ViewerUserId, IsAdmin, ct));
}
