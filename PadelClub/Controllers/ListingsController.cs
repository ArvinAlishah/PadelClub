using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
namespace PadelClub.Controllers;

[Route("api/listings")]
public class ListingsController : ApiControllerBase
{
    private const int MaxImages = 10;
    private const int MaxActiveListingsPerUser = 10;   // طبق سند قابل تنظیم است
    private const int PublishDurationDays = 60;

    private readonly TimeProvider _time;

    public ListingsController(AppDbContext db, TimeProvider? time = null) : base(db)
    {
        _time = time ?? TimeProvider.System;
    }

    private static readonly ListingStatus[] Live =
        { ListingStatus.Draft, ListingStatus.PendingReview, ListingStatus.Published, ListingStatus.Reserved };

    // ---------- جستجو (عمومی) ----------
    [HttpGet, AllowAnonymous, EnableRateLimiting("search")]
    public async Task<ActionResult<PagedResult<ListingListItemDto>>> Search([FromQuery] ListingSearchQuery q, CancellationToken ct)
    {
        var (page, size) = Paging.Normalize(q.Page, q.PageSize);
        var now = DateTime.UtcNow;

        var query = Db.Listings.AsNoTracking().Where(l => l.IsActive && l.Status == ListingStatus.Published
            && (l.ExpiresAt == null || l.ExpiresAt > now));
        if (q.Type is ListingType type) query = query.Where(l => l.Type == type);
        if (q.CityId is int cityId) query = query.Where(l => l.CityId == cityId);
        if (q.MinPrice is decimal min) query = query.Where(l => l.Price >= min);
        if (q.MaxPrice is decimal max) query = query.Where(l => l.Price <= max);
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var term = q.Q.Trim();
            query = query.Where(l => l.Title.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(l => l.PublishedAt).Skip((page - 1) * size).Take(size)
            .Select(l => new ListingListItemDto(l.Id, l.Type, l.Title, l.Price, l.IsNegotiable, l.CityId, l.City.Name,
                l.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageUrl).FirstOrDefault(), l.PublishedAt))
            .ToListAsync(ct);
        return new PagedResult<ListingListItemDto>(items, total, page, size);
    }

    // ---------- آگهی‌های من ----------
    [HttpGet("mine")]
    public async Task<List<ListingListItemDto>> Mine(CancellationToken ct)
    {
        var uid = CurrentUserId;
        return await Db.Listings.AsNoTracking().Where(l => l.IsActive && l.SellerUserId == uid)
            .OrderByDescending(l => l.Id)
            .Select(l => new ListingListItemDto(l.Id, l.Type, l.Title, l.Price, l.IsNegotiable, l.CityId, l.City.Name,
                l.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageUrl).FirstOrDefault(), l.PublishedAt))
            .ToListAsync(ct);
    }

    // ---------- جزئیات ----------
    [HttpGet("{id:int}"), AllowAnonymous, EnableRateLimiting("public")]
    public async Task<ActionResult<ListingDetailDto>> Get(int id, CancellationToken ct)
    {
        var meta = await Db.Listings.AsNoTracking().Where(l => l.Id == id && l.IsActive)
            .Select(l => new { l.Status, l.SellerUserId, l.ExpiresAt }).FirstOrDefaultAsync(ct);
        if (meta is null) return NotFound();

        var isExpired = meta.ExpiresAt is DateTime expiresAt && expiresAt <= DateTime.UtcNow;
        var publicStatus = meta.Status is ListingStatus.Published or ListingStatus.Reserved or ListingStatus.Sold
            && !(meta.Status == ListingStatus.Published && isExpired);
        if (!publicStatus && !(IsAdmin || meta.SellerUserId == User.GetUserId())) return NotFound();

        // شماره تماس فروشنده عمداً در خروجی نیست؛ فقط بعد از تأیید فروشنده (Inquiry) نمایش داده می‌شود
        return await Db.Listings.AsNoTracking().Where(l => l.Id == id)
            .Select(l => new ListingDetailDto(l.Id, l.Type, l.Status, l.Title, l.Description, l.Price, l.IsNegotiable,
                l.CityId, l.City.Name, l.Address, l.Latitude, l.Longitude, l.AreaSquareMeters, l.CourtsCount,
                l.SharePercent, l.SellerUser.Name + " " + l.SellerUser.LastName,
                l.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageUrl).ToList(), l.PublishedAt, l.ExpiresAt))
            .FirstAsync(ct);
    }

    // ---------- ایجاد پیش‌نویس ----------
    [HttpPost]
    public async Task<ActionResult<ListingDetailDto>> Create(ListingUpsertDto dto, CancellationToken ct)
    {
        var uid = CurrentUserId;

        if (!await Db.KycDocuments.AnyAsync(k => k.UserId == uid && k.Status == KycStatus.Approved, ct))
            return Error(403, "KYC_REQUIRED", "برای ثبت آگهی ابتدا باید احراز هویت شما تأیید شود");

        var now = DateTime.UtcNow;
        var activeCount = await Db.Listings.CountAsync(l => l.SellerUserId == uid && l.IsActive && Live.Contains(l.Status)
            && !(l.Status == ListingStatus.Published && l.ExpiresAt != null && l.ExpiresAt <= now), ct);
        if (activeCount >= MaxActiveListingsPerUser)
            return Error(409, "LISTING_LIMIT", $"حداکثر {MaxActiveListingsPerUser} آگهی فعال مجاز است");

        var invalid = await ValidateAsync(dto, ct);
        if (invalid is not null) return invalid;

        var listing = new Listing { SellerUserId = uid, Status = ListingStatus.Draft, CreatedAt = DateTime.UtcNow };
        Apply(listing, dto);
        Db.Listings.Add(listing);
        await Db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(Get), new { id = listing.Id }, (await Get(listing.Id, ct)).Value);
    }

    // ---------- ویرایش ----------
    // پیش‌نویس/ردشده: مستقیم. منتشرشده: به‌صورت Revision منتظر تأیید ادمین می‌ماند
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ListingUpsertDto dto, CancellationToken ct)
    {
        var uid = CurrentUserId;
        var listing = await Db.Listings.Include(l => l.Images)
            .FirstOrDefaultAsync(l => l.Id == id && l.IsActive && l.SellerUserId == uid, ct);
        if (listing is null) return NotFound();

        var invalid = await ValidateAsync(dto, ct);
        if (invalid is not null) return invalid;

        switch (listing.Status)
        {
            case ListingStatus.Draft:
            case ListingStatus.Rejected:
            case ListingStatus.PendingReview:
                Apply(listing, dto);
                await Db.SaveChangesAsync(ct);
                return NoContent();

            case ListingStatus.Published:
            case ListingStatus.Reserved:
                if (await Db.ListingRevisions.AnyAsync(r => r.ListingId == id && r.Status == ListingRevisionStatus.Pending, ct))
                    return Error(409, "REVISION_PENDING", "ویرایش قبلی هنوز در انتظار تأیید است");

                Db.ListingRevisions.Add(new ListingRevision
                {
                    ListingId = id, ChangesJson = JsonSerializer.Serialize(dto),
                    Status = ListingRevisionStatus.Pending, CreatedAt = DateTime.UtcNow
                });
                await Db.SaveChangesAsync(ct);
                return Accepted(new { message = "تغییرات پس از تأیید ادمین اعمال می‌شود" });

            default:
                return Error(409, "LISTING_LOCKED", "این آگهی قابل ویرایش نیست");
        }
    }

    // ---------- ارسال برای بررسی ----------
    [HttpPost("{id:int}/submit")]
    public async Task<IActionResult> Submit(int id, CancellationToken ct)
    {
        var uid = CurrentUserId;
        var listing = await Db.Listings.Include(l => l.Images)
            .FirstOrDefaultAsync(l => l.Id == id && l.IsActive && l.SellerUserId == uid, ct);
        if (listing is null) return NotFound();
        if (listing.Status is not (ListingStatus.Draft or ListingStatus.Rejected))
            return Error(409, "INVALID_STATE_TRANSITION", "فقط پیش‌نویس یا آگهی ردشده قابل ارسال است");
        if (listing.Images.Count == 0)
            return Error(400, "IMAGE_REQUIRED", "حداقل یک عکس لازم است");

        listing.Status = ListingStatus.PendingReview;
        listing.RejectionReason = null;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- حذف توسط فروشنده ----------
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var uid = CurrentUserId;
        var listing = await Db.Listings.FirstOrDefaultAsync(l => l.Id == id && l.IsActive && l.SellerUserId == uid, ct);
        if (listing is null) return NotFound();
        if (listing.Status == ListingStatus.Reserved)
            return Error(409, "LISTING_RESERVED", "آگهی رزروشده قابل حذف نیست");
        if (await Db.Offers.AnyAsync(o => o.ListingId == id && o.Status == OfferStatus.Accepted, ct))
            return Error(409, "HAS_ACCEPTED_OFFER", "این آگهی پیشنهاد پذیرفته‌شده دارد");

        listing.IsActive = false;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- ادمین ----------
    [HttpGet("review-queue"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<List<ListingListItemDto>> ReviewQueue(CancellationToken ct)
        => await Db.Listings.AsNoTracking().Where(l => l.IsActive && l.Status == ListingStatus.PendingReview)
            .OrderBy(l => l.CreatedAt)
            .Select(l => new ListingListItemDto(l.Id, l.Type, l.Title, l.Price, l.IsNegotiable, l.CityId, l.City.Name,
                l.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageUrl).FirstOrDefault(), l.PublishedAt))
            .ToListAsync(ct);

    [HttpPost("{id:int}/approve"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Approve(int id, CancellationToken ct)
    {
        var listing = await Db.Listings.FirstOrDefaultAsync(l => l.Id == id && l.IsActive, ct);
        if (listing is null) return NotFound();
        if (listing.Status != ListingStatus.PendingReview)
            return Error(409, "INVALID_STATE_TRANSITION", "آگهی در انتظار بررسی نیست");

        var now = DateTime.UtcNow;
        listing.Status = ListingStatus.Published;
        listing.PublishedAt = now;
        listing.ExpiresAt = now.AddDays(PublishDurationDays);
        listing.ReviewedByUserId = CurrentUserId;
        listing.ReviewedAt = now;
        listing.RejectionReason = null;
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "listing.approve", "Listing", listing.Id.ToString(),
            AuditLogFactory.Json(new { status = ListingStatus.PendingReview }),
            AuditLogFactory.Json(new { status = listing.Status, publishedAt = listing.PublishedAt, expiresAt = listing.ExpiresAt, reviewedByUserId = CurrentUserId }),
            HttpContext, _time));
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/reject"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Reject(int id, ListingRejectDto dto, CancellationToken ct)
    {
        var listing = await Db.Listings.FirstOrDefaultAsync(l => l.Id == id && l.IsActive, ct);
        if (listing is null) return NotFound();
        if (listing.Status != ListingStatus.PendingReview)
            return Error(409, "INVALID_STATE_TRANSITION", "آگهی در انتظار بررسی نیست");

        listing.Status = ListingStatus.Rejected;
        listing.RejectionReason = dto.Reason;
        listing.ReviewedByUserId = CurrentUserId;
        listing.ReviewedAt = DateTime.UtcNow;
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "listing.reject", "Listing", listing.Id.ToString(),
            AuditLogFactory.Json(new { status = ListingStatus.PendingReview }),
            AuditLogFactory.Json(new { status = listing.Status, rejectionReason = dto.Reason, reviewedByUserId = CurrentUserId }),
            HttpContext, _time));
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("revisions/{revisionId:int}/approve"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> ApproveRevision(int revisionId, CancellationToken ct)
    {
        var rev = await Db.ListingRevisions.FirstOrDefaultAsync(r => r.Id == revisionId && r.Status == ListingRevisionStatus.Pending, ct);
        if (rev is null) return NotFound();

        var listing = await Db.Listings.Include(l => l.Images).FirstAsync(l => l.Id == rev.ListingId, ct);
        var dto = JsonSerializer.Deserialize<ListingUpsertDto>(rev.ChangesJson);
        if (dto is null) return Error(500, "BAD_REVISION", "داده ویرایش نامعتبر است");

        Apply(listing, dto);
        rev.Status = ListingRevisionStatus.Approved;
        rev.ReviewedByUserId = CurrentUserId;
        rev.ReviewedAt = DateTime.UtcNow;
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "listing.revision.approve", "ListingRevision", rev.Id.ToString(),
            AuditLogFactory.Json(new { status = ListingRevisionStatus.Pending }),
            AuditLogFactory.Json(new { status = rev.Status, listingId = rev.ListingId, reviewedByUserId = CurrentUserId }),
            HttpContext, _time));
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("revisions/{revisionId:int}/reject"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> RejectRevision(int revisionId, ListingRejectDto dto, CancellationToken ct)
    {
        var rev = await Db.ListingRevisions.FirstOrDefaultAsync(r => r.Id == revisionId && r.Status == ListingRevisionStatus.Pending, ct);
        if (rev is null) return NotFound();

        rev.Status = ListingRevisionStatus.Rejected;
        rev.RejectionReason = dto.Reason;
        rev.ReviewedByUserId = CurrentUserId;
        rev.ReviewedAt = DateTime.UtcNow;
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "listing.revision.reject", "ListingRevision", rev.Id.ToString(),
            AuditLogFactory.Json(new { status = ListingRevisionStatus.Pending }),
            AuditLogFactory.Json(new { status = rev.Status, listingId = rev.ListingId, rejectionReason = dto.Reason, reviewedByUserId = CurrentUserId }),
            HttpContext, _time));
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- کمکی‌ها ----------
    private async Task<ObjectResult?> ValidateAsync(ListingUpsertDto dto, CancellationToken ct)
    {
        if (!await Db.Cities.AnyAsync(c => c.Id == dto.CityId && c.IsActive, ct))
            return Error(400, "INVALID_CITY", "شهر معتبر نیست");
        if (dto.ImageUrls.Count > MaxImages)
            return Error(400, "TOO_MANY_IMAGES", $"حداکثر {MaxImages} عکس مجاز است");
        if (dto.Type == ListingType.ClubShare && dto.SharePercent is null)
            return Error(400, "SHARE_REQUIRED", "برای فروش سهم، درصد سهم لازم است");
        return null;
    }

    private static void Apply(Listing l, ListingUpsertDto dto)
    {
        l.Type = dto.Type;
        l.Title = dto.Title.Trim();
        l.Description = dto.Description;
        l.Price = dto.Price;
        l.IsNegotiable = dto.IsNegotiable;
        l.CityId = dto.CityId;
        l.Address = dto.Address;
        l.Latitude = dto.Latitude;
        l.Longitude = dto.Longitude;
        l.AreaSquareMeters = dto.AreaSquareMeters;
        l.CourtsCount = dto.CourtsCount;
        l.SharePercent = dto.Type == ListingType.ClubShare ? dto.SharePercent : null;

        l.Images.Clear();
        for (var i = 0; i < dto.ImageUrls.Count; i++)
            l.Images.Add(new ListingImage { ImageUrl = dto.ImageUrls[i], IsMain = i == 0, DisplayOrder = i });
    }
}
