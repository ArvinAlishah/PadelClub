using Microsoft.AspNetCore.Mvc;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/favorites")]
public class FavoritesController(AppDbContext db, FavoriteService favorites) : ApiControllerBase(db)
{
    [HttpGet]
    public async Task<ActionResult<Paged<FavoriteDto>>> Mine(
        [FromQuery] string? type, [FromQuery] PageQueryDto page, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        if (type is not (null or "club" or "court"))
            return Error(400, "INVALID_TYPE", "نوع فقط می‌تواند club یا court باشد");
        return Ok(await favorites.ListAsync(me, type, page, ct));
    }

    [HttpPut("clubs/{clubId:int}")]
    public async Task<IActionResult> PutClub(int clubId, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await favorites.AddClubAsync(me, clubId, ct);
        return Respond(result);
    }

    [HttpDelete("clubs/{clubId:int}")]
    public async Task<IActionResult> DeleteClub(int clubId, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await favorites.RemoveClubAsync(me, clubId, ct);
        return Respond(result);
    }

    [HttpPut("courts/{courtId:int}")]
    public async Task<IActionResult> PutCourt(int courtId, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await favorites.AddCourtAsync(me, courtId, ct);
        return Respond(result);
    }

    [HttpDelete("courts/{courtId:int}")]
    public async Task<IActionResult> DeleteCourt(int courtId, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var result = await favorites.RemoveCourtAsync(me, courtId, ct);
        return Respond(result);
    }
}
