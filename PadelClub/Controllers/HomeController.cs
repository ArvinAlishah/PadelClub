using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

// صفحه اصلی سایت؛ عمومی است و اگر کاربر وارد شده باشد بازی‌های باز شخصی‌سازی می‌شود
[Route("api/home")]
[AllowAnonymous]
public class HomeController(HomeService home) : AppControllerBase
{
    [HttpGet]
    public Task<HomeDto> Get([FromQuery] int? cityId, [FromQuery] int? sportId, [FromQuery] int count = 10,
        CancellationToken ct = default)
        => home.GetHomeAsync(cityId, sportId, count, ct);

    [HttpGet("courts")]
    public Task<List<CourtCardDto>> Courts([FromQuery] int? cityId, [FromQuery] int? sportId,
        [FromQuery] int count = 10, CancellationToken ct = default)
        => home.GetCourtsAsync(cityId, sportId, count, ct);

    [HttpGet("clubs")]
    public Task<List<ClubCardDto>> Clubs([FromQuery] int? cityId, [FromQuery] int? sportId,
        [FromQuery] int count = 10, CancellationToken ct = default)
        => home.GetClubsAsync(cityId, sportId, count, ct);

    [HttpGet("open-matches")]
    public Task<List<OpenMatchCardDto>> OpenMatches([FromQuery] int? cityId, [FromQuery] int count = 10,
        CancellationToken ct = default)
        => home.GetOpenMatchesAsync(cityId, count, ViewerUserId, ct);
}
