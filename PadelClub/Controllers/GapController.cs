using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Controllers;

[Route("api")]
public class GapController : ApiControllerBase
{
    public GapController(AppDbContext db) : base(db) { }

    // خدمات جانبی زمین برای فرم رزرو
    [HttpGet("courts/{courtId:int}/extras"), AllowAnonymous]
    public async Task<IActionResult> CourtExtras(int courtId, CancellationToken ct)
        => Ok(await Db.Extras.AsNoTracking()
            .Where(e => Db.Courts.Any(c => c.Id == courtId && c.ClubId == e.ClubId) && e.IsActive)
            .Select(e => new { e.Id, e.Name, e.Price, e.PricingType }).ToListAsync(ct));

    // سفارش‌های باشگاه‌های فروشنده (ادمین: همه)
    [HttpGet("seller/orders"), Authorize(Policy = Policies.ClubOperations)]
    public async Task<IActionResult> SellerOrders(CancellationToken ct)
    {
        var uid = CurrentUserId; var admin = IsAdmin;
        return Ok(await Db.Orders.AsNoTracking()
            .Where(o => admin || Db.Clubs.Any(c => c.Id == o.ClubId && c.RentalOwnerProfile.UserId == uid)
                        || Db.ClubStaffs.Any(s => s.ClubId == o.ClubId && s.UserId == uid && s.IsActive))
            .OrderByDescending(o => o.Id).Take(200)
            .Select(o => new { o.Id, o.Status, o.TotalAmount, o.DeliveryAddress, o.CreatedAt }).ToListAsync(ct));
    }

    [HttpGet("admin/listing-revisions"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Revisions(CancellationToken ct)
        => Ok(await Db.ListingRevisions.AsNoTracking().Where(r => r.Status == ListingRevisionStatus.Pending)
            .OrderBy(r => r.Id).Select(r => new { r.Id, r.ListingId, currentTitle = r.Listing.Title, r.ChangesJson }).ToListAsync(ct));
}
