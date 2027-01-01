using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
namespace PadelClub.Controllers;

[Route("api/clubs")]
public class ClubsController : ApiControllerBase
{
    private const int MaxImages = 14;
    private const int MaxTags = 20;

    // انتقال‌های مجاز چرخه تأیید
    private static readonly Dictionary<ClubStatus, ClubStatus[]> Allowed = new()
    {
        [ClubStatus.Draft] = new[] { ClubStatus.PendingReview, ClubStatus.Archived },
        [ClubStatus.PendingReview] = new[] { ClubStatus.Approved, ClubStatus.Rejected },
        [ClubStatus.Rejected] = new[] { ClubStatus.PendingReview, ClubStatus.Archived },
        [ClubStatus.Approved] = new[] { ClubStatus.Suspended, ClubStatus.Archived },
        [ClubStatus.Suspended] = new[] { ClubStatus.Approved, ClubStatus.Archived },
        [ClubStatus.Archived] = Array.Empty<ClubStatus>(),
    };

    public ClubsController(AppDbContext db) : base(db) { }

    // ---------- جستجو (عمومی) ----------
    [HttpGet, AllowAnonymous]
    public async Task<ActionResult<PagedResult<ClubListItemDto>>> Search([FromQuery] ClubSearchQuery q, CancellationToken ct)
    {
        var (page, size) = Paging.Normalize(q.Page, q.PageSize);

        var query = Db.Clubs.AsNoTracking().Where(c => c.IsActive && c.Status == ClubStatus.Approved);
        if (q.CityId is int cityId) query = query.Where(c => c.CityId == cityId);
        if (q.SportId is int sportId)
            query = query.Where(c => c.Courts.Any(x => x.IsActive && x.SportId == sportId && x.Sport.IsActive));
        if (q.MinRating is double minRating)
            query = query.Where(c => c.Reviews.Any(r => r.IsActive && r.Status == ReviewStatus.Approved)
                && c.Reviews.Where(r => r.IsActive && r.Status == ReviewStatus.Approved).Select(r => (double?)r.Rating).Average() >= minRating);
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var term = q.Q.Trim();
            query = query.Where(c => c.Name.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(q.Tag))
        {
            var tag = q.Tag.Trim();
            query = query.Where(c => Db.ClubTags.Any(t => t.ClubId == c.Id && t.Name == tag));
        }

        var ordered = q.Sort switch
        {
            "name" => query.OrderBy(c => c.Name),
            "newest" => query.OrderByDescending(c => c.Id),
            _ => query.OrderByDescending(c => c.AverageRating).ThenByDescending(c => c.RatingCount),
        };

        var total = await query.CountAsync(ct);
        var items = await ordered.Skip((page - 1) * size).Take(size)
            .Select(c => new ClubListItemDto(c.Id, c.Name, c.CityId, c.City.Name,
                c.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageUrl).FirstOrDefault(),
                c.AverageRating, c.RatingCount, c.Courts.Count(x => x.IsActive)))
            .ToListAsync(ct);

        return new PagedResult<ClubListItemDto>(items, total, page, size);
    }

    // ---------- جزئیات ----------
    [HttpGet("{id:int}"), AllowAnonymous]
    public async Task<ActionResult<ClubDetailDto>> Get(int id, CancellationToken ct)
    {
        var meta = await Db.Clubs.AsNoTracking().Where(c => c.Id == id && c.IsActive)
            .Select(c => new { c.Status, OwnerUserId = c.RentalOwnerProfile.UserId }).FirstOrDefaultAsync(ct);
        if (meta is null) return NotFound();

        // باشگاه تأییدنشده فقط برای مالک و ادمین دیده می‌شود
        if (meta.Status != ClubStatus.Approved && !(IsAdmin || meta.OwnerUserId == User.GetUserId()))
            return NotFound();

        return await LoadDetail(id, ct);
    }

    // ---------- ایجاد ----------
    [HttpPost, Authorize(Policy = Policies.ClubManage)]
    public async Task<ActionResult<ClubDetailDto>> Create(ClubUpsertDto dto, CancellationToken ct)
    {
        var uid = CurrentUserId;

        // فقط اجاره‌دهنده‌ی تأییدشده توسط ادمین می‌تواند باشگاه بسازد (RentalOwnerController.Apply)
        var owner = await Db.RentalOwnerProfiles.FirstOrDefaultAsync(r => r.UserId == uid && r.IsActive, ct);
        if (owner is null || !owner.IsVerified)
            return Error(403, "OWNER_NOT_VERIFIED", "ابتدا باید درخواست اجاره‌دهندگی شما توسط ادمین تأیید شود");
        if (await Db.Clubs.AnyAsync(c => c.RentalOwnerProfileId == owner.Id && c.IsActive, ct))
            return Error(409, "CLUB_ALREADY_EXISTS", "برای این حساب قبلاً باشگاه ثبت شده است");

        var invalid = await ValidateAsync(dto, ct);
        if (invalid is not null) return invalid;

        var club = new Club { RentalOwnerProfileId = owner.Id, Status = ClubStatus.Draft };
        Apply(club, dto);
        Db.Clubs.Add(club);
        Db.ClubStatusHistories.Add(new ClubStatusHistory
        {
            Club = club, FromStatus = null, ToStatus = ClubStatus.Draft,
            ChangedByUserId = uid, CreatedAt = DateTime.UtcNow
        });
        await Db.SaveChangesAsync(ct);

        await ReplaceTagsAsync(club.Id, dto.Tags, ct);
        return CreatedAtAction(nameof(Get), new { id = club.Id }, await LoadDetail(club.Id, ct));
    }

    // ---------- ویرایش ----------
    [HttpPut("{id:int}"), Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> Update(int id, ClubUpsertDto dto, CancellationToken ct)
    {
        var club = await Db.Clubs.Include(c => c.Images).Include(c => c.RentalOwnerProfile)
            .FirstOrDefaultAsync(c => c.Id == id && c.IsActive, ct);
        if (club is null) return NotFound();
        if (!CanManage(club)) return Error(403, "FORBIDDEN", "این باشگاه متعلق به شما نیست");
        if (club.Status == ClubStatus.Archived)
            return Error(409, "CLUB_ARCHIVED", "باشگاه بایگانی‌شده قابل ویرایش نیست");

        var invalid = await ValidateAsync(dto, ct);
        if (invalid is not null) return invalid;

        Apply(club, dto);
        await Db.SaveChangesAsync(ct);
        await ReplaceTagsAsync(club.Id, dto.Tags, ct);
        return NoContent();
    }

    // ---------- ارسال برای بررسی ادمین ----------
    [HttpPost("{id:int}/submit"), Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> Submit(int id, CancellationToken ct)
    {
        var club = await Db.Clubs.Include(c => c.Images).Include(c => c.RentalOwnerProfile)
            .FirstOrDefaultAsync(c => c.Id == id && c.IsActive, ct);
        if (club is null) return NotFound();
        if (!CanManage(club)) return Error(403, "FORBIDDEN", "این باشگاه متعلق به شما نیست");

        // حداقل‌های لازم برای بررسی
        if (string.IsNullOrWhiteSpace(club.Description) || club.Images.Count == 0)
            return Error(400, "INCOMPLETE_CLUB", "توضیحات و حداقل یک عکس لازم است");
        if (!await Db.Courts.AnyAsync(x => x.ClubId == id && x.IsActive, ct))
            return Error(400, "NO_COURT", "حداقل یک زمین باید ثبت شود");

        return await ChangeStatusAsync(club, ClubStatus.PendingReview, null, ct);
    }

    // ---------- بایگانی (حذف توسط مالک) ----------
    [HttpDelete("{id:int}"), Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> Archive(int id, CancellationToken ct)
    {
        var club = await Db.Clubs.Include(c => c.RentalOwnerProfile)
            .FirstOrDefaultAsync(c => c.Id == id && c.IsActive, ct);
        if (club is null) return NotFound();
        if (!CanManage(club)) return Error(403, "FORBIDDEN", "این باشگاه متعلق به شما نیست");

        var now = DateTime.UtcNow;
        var hasFuture = await Db.CourtBookings.AnyAsync(b =>
            b.CourtTimeSlot.Court.ClubId == id && b.CourtTimeSlot.StartTime > now &&
            (b.Status == CourtBookingStatus.PendingPayment || b.Status == CourtBookingStatus.Confirmed), ct);
        if (hasFuture)
            return Error(409, "HAS_FUTURE_BOOKINGS", "تا وقتی رزرو آینده فعال وجود دارد بایگانی ممکن نیست");

        return await ChangeStatusAsync(club, ClubStatus.Archived, null, ct);
    }

    // ---------- ادمین ----------
    [HttpPost("{id:int}/approve"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Approve(int id, CancellationToken ct)
    {
        var club = await Db.Clubs.FirstOrDefaultAsync(c => c.Id == id && c.IsActive, ct);
        return club is null ? NotFound() : await ChangeStatusAsync(club, ClubStatus.Approved, null, ct);
    }

    [HttpPost("{id:int}/reject"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Reject(int id, ClubRejectDto dto, CancellationToken ct)
    {
        var club = await Db.Clubs.FirstOrDefaultAsync(c => c.Id == id && c.IsActive, ct);
        return club is null ? NotFound() : await ChangeStatusAsync(club, ClubStatus.Rejected, dto.Reason, ct);
    }

    [HttpPost("{id:int}/suspend"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Suspend(int id, ClubRejectDto dto, CancellationToken ct)
    {
        var club = await Db.Clubs.FirstOrDefaultAsync(c => c.Id == id && c.IsActive, ct);
        return club is null ? NotFound() : await ChangeStatusAsync(club, ClubStatus.Suspended, dto.Reason, ct);
    }

    // ---------- کمکی‌ها ----------
    private bool CanManage(Club club) => IsAdmin || club.RentalOwnerProfile.UserId == CurrentUserId;

    private async Task<IActionResult> ChangeStatusAsync(Club club, ClubStatus to, string? reason, CancellationToken ct)
    {
        if (!Allowed[club.Status].Contains(to))
            return Error(409, "INVALID_STATE_TRANSITION", $"انتقال از {club.Status} به {to} مجاز نیست");

        var fromStatus = club.Status;
        Db.ClubStatusHistories.Add(new ClubStatusHistory
        {
            ClubId = club.Id, FromStatus = fromStatus, ToStatus = to,
            ChangedByUserId = CurrentUserId, Reason = reason, CreatedAt = DateTime.UtcNow
        });
        club.Status = to;
        Db.AuditLogs.Add(new AuditLog
        {
            UserId = CurrentUserId,
            Action = "club.status",
            EntityType = "Club",
            EntityId = club.Id.ToString(),
            OldValuesJson = AuditLogFactory.Json(new { status = (int)fromStatus }),
            NewValuesJson = AuditLogFactory.Json(new { status = (int)to, reason }),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            RequestId = HttpContext.TraceIdentifier,
            CreatedAt = DateTime.UtcNow,
        });
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<ObjectResult?> ValidateAsync(ClubUpsertDto dto, CancellationToken ct)
    {
        if (!await Db.Cities.AnyAsync(c => c.Id == dto.CityId && c.IsActive, ct))
            return Error(400, "INVALID_CITY", "شهر معتبر نیست");
        if (dto.ImageUrls is { Count: > MaxImages })
            return Error(400, "TOO_MANY_IMAGES", $"حداکثر {MaxImages} عکس مجاز است");
        if (dto.Tags is { Count: > MaxTags })
            return Error(400, "TOO_MANY_TAGS", $"حداکثر {MaxTags} تگ مجاز است");
        return null;
    }

    private static void Apply(Club club, ClubUpsertDto dto)
    {
        club.Name = dto.Name.Trim();
        club.Description = dto.Description;
        club.EstablishmentYear = dto.EstablishmentYear;
        club.CityId = dto.CityId;
        club.Address = dto.Address;
        club.PhoneNumber = dto.PhoneNumber;
        club.Latitude = dto.Latitude;
        club.Longitude = dto.Longitude;

        if (dto.ImageUrls is not null)
        {
            club.Images.Clear();
            for (var i = 0; i < dto.ImageUrls.Count; i++)
                club.Images.Add(new ClubImage { ImageUrl = dto.ImageUrls[i], IsMain = i == 0, DisplayOrder = i });
        }
    }

    private async Task ReplaceTagsAsync(int clubId, List<string>? tags, CancellationToken ct)
    {
        if (tags is null) return;
        var old = await Db.ClubTags.Where(t => t.ClubId == clubId).ToListAsync(ct);
        Db.ClubTags.RemoveRange(old);
        foreach (var name in tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct())
            Db.ClubTags.Add(new ClubTag { ClubId = clubId, Name = name });
        await Db.SaveChangesAsync(ct);
    }

    private async Task<ClubDetailDto> LoadDetail(int id, CancellationToken ct)
        => await Db.Clubs.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new ClubDetailDto(c.Id, c.Name, c.Description, c.EstablishmentYear, c.CityId, c.City.Name,
                c.Address, c.PhoneNumber, c.Latitude, c.Longitude,
                c.Reviews.Where(r => r.IsActive && r.Status == ReviewStatus.Approved).Select(r => (double?)r.Rating).Average() ?? 0,
                c.Reviews.Count(r => r.IsActive && r.Status == ReviewStatus.Approved), c.Status,
                c.Images.OrderBy(i => i.DisplayOrder).Select(i => new ClubImageDto(i.ImageUrl, i.IsMain, i.DisplayOrder)).ToList(),
                c.Courts.Where(x => x.IsActive).Select(x => new CourtSummaryDto(x.Id, x.Name, x.HourlyRate, x.Features,
                    x.SportId, x.Sport.Name, x.IsIndoor)).ToList(),
                Db.ClubTags.Where(t => t.ClubId == c.Id).Select(t => t.Name).ToList()))
            .FirstAsync(ct);
}
