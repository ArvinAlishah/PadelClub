using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace PadelClub.Controllers;

[Route("api/courts")]
[AllowAnonymous]
[EnableRateLimiting("public")]
public class CourtPublicController(CourtPublicService courts) : AppControllerBase
{
    [HttpGet("{courtId:int}")]
    public async Task<ActionResult<CourtDetailDto>> Get(int courtId, CancellationToken ct)
        => Respond(await courts.GetDetailAsync(courtId, ct));

    [HttpGet("{courtId:int}/slot-matrix")]
    public async Task<ActionResult<CourtSlotMatrixDto>> SlotMatrix(int courtId, [FromQuery] DateTime? date, CancellationToken ct)
        => Respond(await courts.GetSlotMatrixAsync(courtId, date, ct));

    [HttpGet("availability/batch")]
    public async Task<ActionResult<List<BatchAvailabilityItemDto>>> BatchAvailability(
        [FromQuery] List<int> courtIds, [FromQuery] DateTime? date, [FromQuery] string? time, CancellationToken ct)
        => Respond(await courts.GetBatchAvailabilityAsync(courtIds, date, time, ct));

    [HttpPost("availability/batch")]
    public async Task<ActionResult<List<BatchAvailabilityItemDto>>> BatchAvailabilityPost(
        BatchAvailabilityRequestDto dto, CancellationToken ct)
        => Respond(await courts.GetBatchAvailabilityAsync(dto.CourtIds, dto.Date == default ? null : dto.Date, dto.Time, ct));

    // تقویم ساعت‌های خالی چند روز آینده؛ ساعت‌های دقیق هر روز: GET api/courts/{id}/availability?date=
    [HttpGet("{courtId:int}/availability/summary")]
    public async Task<ActionResult<List<DayAvailabilityDto>>> Summary(int courtId, [FromQuery] DateTime? from, [FromQuery] int days = 7, CancellationToken ct = default)
        => Respond(await courts.GetDaySummariesAsync(courtId, from, days, ct));
}
