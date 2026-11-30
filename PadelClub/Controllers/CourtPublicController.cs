using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

[Route("api/courts")]
[AllowAnonymous]
public class CourtPublicController(CourtPublicService courts) : AppControllerBase
{
    [HttpGet("{courtId:int}")]
    public async Task<ActionResult<CourtDetailDto>> Get(int courtId, CancellationToken ct)
        => Respond(await courts.GetDetailAsync(courtId, ct));

    // تقویم ساعت‌های خالی چند روز آینده؛ ساعت‌های دقیق هر روز: GET api/courts/{id}/availability?date=
    [HttpGet("{courtId:int}/availability/summary")]
    public async Task<ActionResult<List<DayAvailabilityDto>>> Summary(int courtId, [FromQuery] DateTime? from, [FromQuery] int days = 7, CancellationToken ct = default)
        => Respond(await courts.GetDaySummariesAsync(courtId, from, days, ct));
}
