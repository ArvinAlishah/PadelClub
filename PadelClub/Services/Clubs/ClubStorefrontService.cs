using System.Globalization;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Dtos;

namespace PadelClub.Services;

// غرفه‌ی دیجیتال باشگاه: اطلاعات، زمین‌ها، تورنمنت‌ها، بازی‌های باز، نظرات و محصولات بازارچه
public class ClubStorefrontService(AppDbContext db, CardQueryService cards, TournamentQueryService tournaments,
    PlayerProfileService players, ClubAccessService access, SlotService slots, TimeProvider time)
{
    private static readonly Dictionary<DayOfWeek, string> PersianDays = new()
    {
        [DayOfWeek.Saturday] = "شنبه", [DayOfWeek.Sunday] = "یکشنبه", [DayOfWeek.Monday] = "دوشنبه",
        [DayOfWeek.Tuesday] = "سه‌شنبه", [DayOfWeek.Wednesday] = "چهارشنبه", [DayOfWeek.Thursday] = "پنجشنبه",
        [DayOfWeek.Friday] = "جمعه"
    };

    public async Task<ServiceResult<ClubStorefrontDto>> GetAsync(int clubId, int? viewerUserId, bool isAdmin, CancellationToken ct, DateTime? date = null)
    {
        var status = await db.Clubs.AsNoTracking().Where(c => c.Id == clubId && c.IsActive)
            .Select(c => (ClubStatus?)c.Status).FirstOrDefaultAsync(ct);
        if (status is null) return ServiceResult<ClubStorefrontDto>.Fail(404, "CLUB_NOT_FOUND", "باشگاه پیدا نشد");

        // باشگاه تأییدنشده فقط برای مالک و ادمین دیده می‌شود
        if (status != ClubStatus.Approved)
        {
            var allowed = viewerUserId is int uid && await access.CanManageAsync(clubId, uid, isAdmin, ct);
            if (!allowed) return ServiceResult<ClubStorefrontDto>.Fail(404, "CLUB_NOT_FOUND", "باشگاه پیدا نشد");
        }

        var raw = await db.Clubs.AsNoTracking().Where(c => c.Id == clubId)
            .Select(c => new
            {
                Header = new ClubHeaderDto(c.Id, c.Name, c.Description, c.EstablishmentYear, c.CityId, c.City.Name,
                    c.Address, c.PhoneNumber, c.Latitude, c.Longitude,
                    c.Reviews.Where(r => r.IsActive && r.Status == ReviewStatus.Approved).Select(r => (double?)r.Rating).Average() ?? 0,
                    c.Reviews.Count(r => r.IsActive && r.Status == ReviewStatus.Approved),
                    c.RentalOwnerProfile.BusinessName, c.Status,
                    c.Images.OrderBy(i => i.DisplayOrder).Select(i => new ClubImageDto(i.ImageUrl, i.IsMain, i.DisplayOrder)).ToList(),
                    db.ClubTags.Where(t => t.ClubId == c.Id).Select(t => t.Name).ToList()),
                Images = c.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.DisplayOrder).Select(i => i.ImageUrl).ToList(),
                ManagerBusiness = c.RentalOwnerProfile.BusinessName,
                ManagerName = c.RentalOwnerProfile.User.Name + " " + c.RentalOwnerProfile.User.LastName,
                CourtsCount = c.Courts.Count(x => x.IsActive),
                Amenities = c.Courts.Where(x => x.IsActive).SelectMany(x => x.Features).Distinct().ToList()
            }).FirstAsync(ct);

        var openingRows = await db.OpeningHours.AsNoTracking().Where(h => h.ClubId == clubId && h.IsActive)
            .OrderBy(h => h.DayOfWeek).ThenBy(h => h.OpenTime).ToListAsync(ct);
        var workingHours = BuildWorkingHours(openingRows);

        var cover = raw.Images.FirstOrDefault();
        var managerDisplay = !string.IsNullOrWhiteSpace(raw.ManagerBusiness)
            ? raw.ManagerBusiness
            : string.IsNullOrWhiteSpace(raw.ManagerName) ? null : raw.ManagerName.Trim();
        var mapUrl = raw.Header.Latitude is double lat && raw.Header.Longitude is double lng
            ? $"https://www.openstreetmap.org/?mlat={lat.ToString(CultureInfo.InvariantCulture)}&mlon={lng.ToString(CultureInfo.InvariantCulture)}#map=16/{lat.ToString(CultureInfo.InvariantCulture)}/{lng.ToString(CultureInfo.InvariantCulture)}"
            : null;
        var isNew = raw.Header.EstablishmentYear >= DateTime.UtcNow.Year - 1;
        var header = raw.Header with
        {
            CoverImageUrl = cover,
            LogoUrl = cover,
            ManagerDisplayName = managerDisplay,
            Amenities = raw.Amenities,
            WorkingHours = workingHours,
            CourtsCount = raw.CourtsCount,
            IsNew = isNew,
            MapUrl = mapUrl
        };

        var courts = await cards.CourtCardsAsync(db.Courts.AsNoTracking().Where(c => c.ClubId == clubId && c.IsActive), 50, ct);
        if (courts.Count > 0)
        {
            var (_, tz) = await slots.GetTimingAsync(clubId, ct);
            var localDate = (date ?? TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, tz)).Date;
            var counts = await slots.GetBatchAvailableCountsAsync(courts.Select(c => c.Id).ToList(), localDate, null, ct);
            courts = courts.Select(c => c with { AvailableSlotsCount = counts.GetValueOrDefault(c.Id) }).ToList();
        }
        var upcoming = await tournaments.UpcomingCardsAsync(6, null, clubId, ct);
        var viewerProfile = viewerUserId is int v ? await players.FindProfileIdAsync(v, ct) : null;
        var openMatches = await cards.OpenMatchCardsAsync(6, null, clubId, viewerProfile, ct);
        var reviews = await cards.ClubReviewsAsync(clubId, 5, ct);
        var products = await db.Products.AsNoTracking().Where(p => p.ClubId == clubId && p.IsActive)
            .OrderBy(p => p.Category).ThenBy(p => p.Name)
            .Select(p => new ProductDto(p.Id, p.ClubId, p.Name, p.Description, p.ImageUrl, p.Category, p.Price, p.StockQuantity))
            .ToListAsync(ct);

        return ServiceResult<ClubStorefrontDto>.Success(new ClubStorefrontDto(header, courts, upcoming, openMatches, reviews, products));
    }

    private static string? BuildWorkingHours(List<Entities.OpeningHour> rows)
    {
        if (rows.Count == 0) return null;
        var parts = new List<string>();
        foreach (var day in new[] { DayOfWeek.Saturday, DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday,
                     DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
        {
            var dayRows = rows.Where(r => r.DayOfWeek == day).ToList();
            if (dayRows.Count == 0) continue;
            if (dayRows.All(r => r.IsClosed))
            {
                parts.Add($"{PersianDays[day]}: تعطیل");
                continue;
            }
            var windows = dayRows.Where(r => !r.IsClosed)
                .Select(r => $"{FormatTime(r.OpenTime)}-{FormatTime(r.CloseTime)}").Distinct();
            parts.Add($"{PersianDays[day]}: {string.Join("، ", windows)}");
        }
        return parts.Count == 0 ? null : string.Join(" | ", parts);
    }

    private static string FormatTime(TimeSpan value) => $"{value.Hours:00}:{value.Minutes:00}";
}
