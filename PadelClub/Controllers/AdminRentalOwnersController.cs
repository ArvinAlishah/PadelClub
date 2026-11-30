using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

[Route("api/admin/rental-owners")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminRentalOwnersController(RentalOwnerService owners, FeaturedService featured) : AppControllerBase
{
    [HttpGet]
    public Task<PagedResult<RentalOwnerAdminDto>> List([FromQuery] bool? verified, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => owners.ListAsync(verified, page, pageSize, ct);

    [HttpPost("{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, CancellationToken ct) => Respond(await owners.ApproveAsync(id, ct));

    [HttpPost("{id:int}/revoke")]
    public async Task<IActionResult> Revoke(int id, CancellationToken ct) => Respond(await owners.RevokeAsync(id, ct));

    // ویژه‌کردن در صفحه اصلی
    [HttpPut("~/api/admin/featured/clubs/{clubId:int}")]
    public async Task<IActionResult> FeatureClub(int clubId, [FromQuery] bool value = true, CancellationToken ct = default)
        => Respond(await featured.SetClubAsync(clubId, value, ct));

    [HttpPut("~/api/admin/featured/courts/{courtId:int}")]
    public async Task<IActionResult> FeatureCourt(int courtId, [FromQuery] bool value = true, CancellationToken ct = default)
        => Respond(await featured.SetCourtAsync(courtId, value, ct));
}
