using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Services;
namespace PadelClub.Controllers;

[Route("api/clubs/{clubId:int}/courts")]
public class CourtsController : ApiControllerBase
{
    public CourtsController(AppDbContext db) : base(db) { }

    [HttpGet, AllowAnonymous, EnableRateLimiting("public")]
    public async Task<ActionResult<List<CourtDto>>> List(int clubId, CancellationToken ct)
    {
        if (!await CanViewClubAsync(clubId, ct)) return NotFound();
        return await Db.Courts.AsNoTracking().Where(c => c.ClubId == clubId && c.IsActive)
            .OrderBy(c => c.Name).Select(CourtValidation.ToDto).ToListAsync(ct);
    }

    [HttpGet("{id:int}"), AllowAnonymous, EnableRateLimiting("public")]
    public async Task<ActionResult<CourtDto>> Get(int clubId, int id, CancellationToken ct)
    {
        if (!await CanViewClubAsync(clubId, ct)) return NotFound();
        var dto = await Db.Courts.AsNoTracking().Where(c => c.Id == id && c.ClubId == clubId && c.IsActive)
            .Select(CourtValidation.ToDto).FirstOrDefaultAsync(ct);
        return dto is null ? NotFound() : dto;
    }

    [HttpPost, Authorize(Policy = Policies.ClubManage)]
    public async Task<ActionResult<CourtDto>> Create(int clubId, CourtUpsertDto dto, CancellationToken ct)
    {
        if (!await CanManageClubAsync(clubId, ct)) return Error(403, "FORBIDDEN", "این باشگاه متعلق به شما نیست");
        var invalid = await CourtValidation.ValidateAsync(Db, clubId, dto, null, ct);
        if (invalid is not null) return Error(invalid.Status, invalid.Code, invalid.Message);

        var court = new Court { ClubId = clubId };
        CourtValidation.Apply(court, dto);
        Db.Courts.Add(court);
        await Db.SaveChangesAsync(ct);

        var created = await Db.Courts.AsNoTracking().Where(c => c.Id == court.Id)
            .Select(CourtValidation.ToDto).FirstAsync(ct);
        return CreatedAtAction(nameof(Get), new { clubId, id = court.Id }, created);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> Update(int clubId, int id, CourtUpsertDto dto, CancellationToken ct)
    {
        if (!await CanManageClubAsync(clubId, ct)) return Error(403, "FORBIDDEN", "این باشگاه متعلق به شما نیست");
        var invalid = await CourtValidation.ValidateAsync(Db, clubId, dto, id, ct);
        if (invalid is not null) return Error(invalid.Status, invalid.Code, invalid.Message);

        var court = await Db.Courts.Include(c => c.Images)
            .FirstOrDefaultAsync(c => c.Id == id && c.ClubId == clubId && c.IsActive, ct);
        if (court is null) return NotFound();

        CourtValidation.Apply(court, dto);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // غیرفعال‌کردن زمین؛ با رزرو آینده فعال مجاز نیست (طبق سند جریمه و امتیاز منفی دارد)
    [HttpDelete("{id:int}"), Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> Deactivate(int clubId, int id, CancellationToken ct)
    {
        if (!await CanManageClubAsync(clubId, ct)) return Error(403, "FORBIDDEN", "این باشگاه متعلق به شما نیست");

        var court = await Db.Courts.FirstOrDefaultAsync(c => c.Id == id && c.ClubId == clubId && c.IsActive, ct);
        if (court is null) return NotFound();

        var now = DateTime.UtcNow;
        var hasFuture = await Db.CourtBookings.AnyAsync(b =>
            b.CourtTimeSlot.CourtId == id && b.CourtTimeSlot.StartTime > now &&
            (b.Status == CourtBookingStatus.PendingPayment || b.Status == CourtBookingStatus.Confirmed), ct);
        if (hasFuture)
            return Error(409, "HAS_FUTURE_BOOKINGS", "این زمین رزرو آینده فعال دارد");

        court.IsActive = false;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- کمکی‌ها ----------
    private async Task<bool> CanViewClubAsync(int clubId, CancellationToken ct)
    {
        var meta = await Db.Clubs.AsNoTracking().Where(c => c.Id == clubId && c.IsActive)
            .Select(c => new { c.Status, OwnerUserId = c.RentalOwnerProfile.UserId }).FirstOrDefaultAsync(ct);
        if (meta is null) return false;
        return meta.Status == ClubStatus.Approved || IsAdmin || meta.OwnerUserId == User.GetUserId();
    }

    private async Task<bool> CanManageClubAsync(int clubId, CancellationToken ct)
    {
        var uid = CurrentUserId;
        return await Db.Clubs.AnyAsync(c => c.Id == clubId && c.IsActive &&
            c.Status != ClubStatus.Archived && (IsAdmin || c.RentalOwnerProfile.UserId == uid), ct);
    }
}
