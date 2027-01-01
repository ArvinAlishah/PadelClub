using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Controllers;

[Route("api/admin/rental-owners")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminRentalOwnersController(RentalOwnerService owners, FeaturedService featured, AppDbContext db, TimeProvider time) : AppControllerBase
{
    [HttpGet]
    public Task<PagedResult<RentalOwnerAdminDto>> List([FromQuery] bool? verified, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => owners.ListAsync(verified, page, pageSize, ct);

    [HttpPost("{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, CancellationToken ct)
    {
        var oldVerified = await db.RentalOwnerProfiles.AsNoTracking()
            .Where(r => r.Id == id).Select(r => (bool?)r.IsVerified).FirstOrDefaultAsync(ct);
        var result = await owners.ApproveAsync(id, ct);
        if (!result.Ok) return Error(result.Status, result.Code!, result.Message!);
        db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "rental-owner.approve", "RentalOwnerProfile", id.ToString(),
            AuditLogFactory.Json(new { isVerified = oldVerified ?? false }),
            AuditLogFactory.Json(new { isVerified = true }),
            HttpContext, time));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/revoke")]
    public async Task<IActionResult> Revoke(int id, CancellationToken ct)
    {
        var oldVerified = await db.RentalOwnerProfiles.AsNoTracking()
            .Where(r => r.Id == id).Select(r => (bool?)r.IsVerified).FirstOrDefaultAsync(ct);
        var result = await owners.RevokeAsync(id, ct);
        if (!result.Ok) return Error(result.Status, result.Code!, result.Message!);
        db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "rental-owner.revoke", "RentalOwnerProfile", id.ToString(),
            AuditLogFactory.Json(new { isVerified = oldVerified ?? false }),
            AuditLogFactory.Json(new { isVerified = false }),
            HttpContext, time));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ویژه‌کردن در صفحه اصلی
    [HttpPut("~/api/admin/featured/clubs/{clubId:int}")]
    public async Task<IActionResult> FeatureClub(int clubId, [FromQuery] bool value = true, CancellationToken ct = default)
    {
        var oldFeatured = await db.Clubs.AsNoTracking()
            .Where(c => c.Id == clubId).Select(c => (bool?)c.IsFeatured).FirstOrDefaultAsync(ct);
        var result = await featured.SetClubAsync(clubId, value, ct);
        if (!result.Ok) return Error(result.Status, result.Code!, result.Message!);
        db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "featured.club.set", "Club", clubId.ToString(),
            AuditLogFactory.Json(new { isFeatured = oldFeatured ?? false }),
            AuditLogFactory.Json(new { isFeatured = value }),
            HttpContext, time));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPut("~/api/admin/featured/courts/{courtId:int}")]
    public async Task<IActionResult> FeatureCourt(int courtId, [FromQuery] bool value = true, CancellationToken ct = default)
    {
        var oldFeatured = await db.Courts.AsNoTracking()
            .Where(c => c.Id == courtId).Select(c => (bool?)c.IsFeatured).FirstOrDefaultAsync(ct);
        var result = await featured.SetCourtAsync(courtId, value, ct);
        if (!result.Ok) return Error(result.Status, result.Code!, result.Message!);
        db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "featured.court.set", "Court", courtId.ToString(),
            AuditLogFactory.Json(new { isFeatured = oldFeatured ?? false }),
            AuditLogFactory.Json(new { isFeatured = value }),
            HttpContext, time));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
