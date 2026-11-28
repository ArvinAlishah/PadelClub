using PadelClub.Api;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Enums;
using PadelPlatform.Domain.Entities;

namespace PadelClub.Controllers;

public record CourtDto(int Id, int ClubId, string Name, string? Description, decimal HourlyRate,
    decimal MinimumBookingPayment, List<string> Features, double AverageRating, int RatingCount,
    List<ClubImageDto> Images);

public sealed class CourtUpsertDto
{
    [Required, MaxLength(200)] public string Name { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }
    [Range(1, 1_000_000_000)] public decimal HourlyRate { get; set; }
    [Range(0, 1_000_000_000)] public decimal MinimumBookingPayment { get; set; }
    public List<string>? Features { get; set; }
    public List<string>? ImageUrls { get; set; }
}

[Route("api/clubs/{clubId:int}/courts")]
public class CourtsController : ApiControllerBase
{
    private const int MaxImages = 14;
    private const int MaxFeatures = 20;

    public CourtsController(AppDbContext db) : base(db) { }

    [HttpGet, AllowAnonymous]
    public async Task<ActionResult<List<CourtDto>>> List(int clubId, CancellationToken ct)
    {
        if (!await CanViewClubAsync(clubId, ct)) return NotFound();
        return await Db.Courts.AsNoTracking().Where(c => c.ClubId == clubId && c.IsActive)
            .OrderBy(c => c.Name).Select(ToDto).ToListAsync(ct);
    }

    [HttpGet("{id:int}"), AllowAnonymous]
    public async Task<ActionResult<CourtDto>> Get(int clubId, int id, CancellationToken ct)
    {
        if (!await CanViewClubAsync(clubId, ct)) return NotFound();
        var dto = await Db.Courts.AsNoTracking().Where(c => c.Id == id && c.ClubId == clubId && c.IsActive)
            .Select(ToDto).FirstOrDefaultAsync(ct);
        return dto is null ? NotFound() : dto;
    }

    [HttpPost, Authorize(Roles = "ClubOwner,Admin,SuperAdmin")]
    public async Task<ActionResult<CourtDto>> Create(int clubId, CourtUpsertDto dto, CancellationToken ct)
    {
        if (!await CanManageClubAsync(clubId, ct)) return Error(403, "FORBIDDEN", "این باشگاه متعلق به شما نیست");
        var invalid = Validate(dto);
        if (invalid is not null) return invalid;

        var court = new Court { ClubId = clubId };
        Apply(court, dto);
        Db.Courts.Add(court);
        await Db.SaveChangesAsync(ct);

        var created = await Db.Courts.AsNoTracking().Where(c => c.Id == court.Id).Select(ToDto).FirstAsync(ct);
        return CreatedAtAction(nameof(Get), new { clubId, id = court.Id }, created);
    }

    [HttpPut("{id:int}"), Authorize(Roles = "ClubOwner,Admin,SuperAdmin")]
    public async Task<IActionResult> Update(int clubId, int id, CourtUpsertDto dto, CancellationToken ct)
    {
        if (!await CanManageClubAsync(clubId, ct)) return Error(403, "FORBIDDEN", "این باشگاه متعلق به شما نیست");
        var invalid = Validate(dto);
        if (invalid is not null) return invalid;

        var court = await Db.Courts.Include(c => c.Images)
            .FirstOrDefaultAsync(c => c.Id == id && c.ClubId == clubId && c.IsActive, ct);
        if (court is null) return NotFound();

        Apply(court, dto);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // غیرفعال‌کردن زمین؛ با رزرو آینده فعال مجاز نیست (طبق سند جریمه و امتیاز منفی دارد)
    [HttpDelete("{id:int}"), Authorize(Roles = "ClubOwner,Admin,SuperAdmin")]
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
    private static readonly System.Linq.Expressions.Expression<Func<Court, CourtDto>> ToDto = c =>
        new CourtDto(c.Id, c.ClubId, c.Name, c.Description, c.HourlyRate, c.MinimumBookingPayment, c.Features,
            c.AverageRating, c.RatingCount,
            c.Images.OrderBy(i => i.DisplayOrder).Select(i => new ClubImageDto(i.ImageUrl, i.IsMain, i.DisplayOrder)).ToList());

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

    private ObjectResult? Validate(CourtUpsertDto dto)
    {
        if (dto.MinimumBookingPayment > dto.HourlyRate)
            return Error(400, "INVALID_MIN_PAYMENT", "حداقل پیش‌پرداخت نمی‌تواند از قیمت ساعتی بیشتر باشد");
        if (dto.ImageUrls is { Count: > MaxImages })
            return Error(400, "TOO_MANY_IMAGES", $"حداکثر {MaxImages} عکس مجاز است");
        if (dto.Features is { Count: > MaxFeatures })
            return Error(400, "TOO_MANY_FEATURES", $"حداکثر {MaxFeatures} ویژگی مجاز است");
        return null;
    }

    private static void Apply(Court court, CourtUpsertDto dto)
    {
        court.Name = dto.Name.Trim();
        court.Description = dto.Description;
        court.HourlyRate = dto.HourlyRate;
        court.MinimumBookingPayment = dto.MinimumBookingPayment;
        court.Features = dto.Features?.Select(f => f.Trim()).Where(f => f.Length > 0).Distinct().ToList() ?? new List<string>();

        if (dto.ImageUrls is not null)
        {
            court.Images.Clear();
            for (var i = 0; i < dto.ImageUrls.Count; i++)
                court.Images.Add(new CourtImage { ImageUrl = dto.ImageUrls[i], IsMain = i == 0, DisplayOrder = i });
        }
    }
}
