using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PadelClub.Dtos;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/reviews")]
[AllowAnonymous]
public class ReviewsController(ReviewService reviews) : AppControllerBase
{
    [HttpPost]
    [EnableRateLimiting("review")]
    public Task<ActionResult<SubmitReviewResponseDto>> Submit(SubmitReviewDto dto, CancellationToken ct)
        => SubmitCore(dto.TargetType, dto.TargetId, dto, ct);

    [HttpPost("~/api/clubs/{clubId:int}/reviews")]
    [EnableRateLimiting("review")]
    public Task<ActionResult<SubmitReviewResponseDto>> SubmitForClub(int clubId, SubmitReviewDto dto, CancellationToken ct)
        => SubmitCore("Club", clubId, dto, ct);

    [HttpPost("~/api/courts/{courtId:int}/reviews")]
    [EnableRateLimiting("review")]
    public Task<ActionResult<SubmitReviewResponseDto>> SubmitForCourt(int courtId, SubmitReviewDto dto, CancellationToken ct)
        => SubmitCore("Court", courtId, dto, ct);

    private async Task<ActionResult<SubmitReviewResponseDto>> SubmitCore(string? type, int targetId, SubmitReviewDto dto, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();
        var clientId = Request.Headers["X-Review-Client"].ToString();
        if (string.IsNullOrWhiteSpace(clientId))
            clientId = Request.Cookies["fixeh_review_id"];
        var hash = ReviewService.AnonymousRequesterHash(ip, userAgent, clientId);
        var result = await reviews.SubmitAsync(type, targetId, dto, hash, ct);
        if (!result.Ok) return Error(result.Status, result.Code!, result.Message!);
        return StatusCode(StatusCodes.Status201Created, result.Value);
    }

    [HttpGet]
    public async Task<ActionResult<ReviewListDto>> List([FromQuery] string? targetType, [FromQuery] int targetId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 10, CancellationToken ct = default)
        => Respond(await reviews.GetApprovedAsync(targetType, targetId, page, pageSize, ct));

    [HttpGet("~/api/clubs/{clubId:int}/reviews")]
    public async Task<ActionResult<ReviewListDto>> ClubList(int clubId, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10, CancellationToken ct = default)
        => Respond(await reviews.GetApprovedAsync("Club", clubId, page, pageSize, ct));

    [HttpGet("~/api/courts/{courtId:int}/reviews")]
    public async Task<ActionResult<ReviewListDto>> CourtList(int courtId, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10, CancellationToken ct = default)
        => Respond(await reviews.GetApprovedAsync("Court", courtId, page, pageSize, ct));

    [HttpGet("summary")]
    public async Task<ActionResult<ReviewSummaryDto>> Summary([FromQuery] string? targetType,
        [FromQuery] int targetId, CancellationToken ct = default)
        => Respond(await reviews.GetSummaryAsync(targetType, targetId, ct));
}
