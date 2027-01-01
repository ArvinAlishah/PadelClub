using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/admin/reviews")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminReviewsController(AppDbContext db, ReviewService reviews, TimeProvider time) : ApiControllerBase(db)
{
    [HttpGet]
    public async Task<ActionResult<List<AdminReviewDto>>> List([FromQuery] string? targetType, [FromQuery] int? targetId,
        [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => Respond(await reviews.GetAdminListAsync(targetType, targetId, status, page, pageSize, ct));

    [HttpPost("{targetType}/{id:int}/approve")]
    public Task<IActionResult> Approve(string targetType, int id, CancellationToken ct)
        => ModerateAsync(targetType, id, "approve", ct);

    [HttpPost("{targetType}/{id:int}/reject")]
    public Task<IActionResult> Reject(string targetType, int id, CancellationToken ct)
        => ModerateAsync(targetType, id, "reject", ct);

    [HttpDelete("{targetType}/{id:int}")]
    public Task<IActionResult> Delete(string targetType, int id, CancellationToken ct)
        => ModerateAsync(targetType, id, "delete", ct);

    private async Task<IActionResult> ModerateAsync(string targetType, int id, string action, CancellationToken ct)
    {
        var result = await reviews.ModerateAsync(targetType, id, action, ct);
        if (!result.Ok) return Error(result.Status, result.Code!, result.Message!);
        var dto = result.Value!;
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, $"review.{action}", "Review", $"{dto.TargetType}:{dto.Id}",
            null, AuditLogFactory.Json(dto), HttpContext, time));
        await Db.SaveChangesAsync(ct);
        return Ok(dto);
    }
}
