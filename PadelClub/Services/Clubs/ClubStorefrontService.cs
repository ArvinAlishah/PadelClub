using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// غرفه‌ی دیجیتال باشگاه: اطلاعات، زمین‌ها به صورت کارت، تورنمنت‌ها، بازی‌های باز و نظرات
public class ClubStorefrontService(AppDbContext db, CardQueryService cards, TournamentQueryService tournaments,
    PlayerProfileService players, ClubAccessService access)
{
    public async Task<ServiceResult<ClubStorefrontDto>> GetAsync(int clubId, int? viewerUserId, bool isAdmin, CancellationToken ct)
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

        var header = await db.Clubs.AsNoTracking().Where(c => c.Id == clubId)
            .Select(c => new ClubHeaderDto(c.Id, c.Name, c.Description, c.EstablishmentYear, c.CityId, c.City.Name,
                c.Address, c.PhoneNumber, c.Latitude, c.Longitude, c.AverageRating, c.RatingCount,
                c.RentalOwnerProfile.BusinessName, c.Status,
                c.Images.OrderBy(i => i.DisplayOrder).Select(i => new ClubImageDto(i.ImageUrl, i.IsMain, i.DisplayOrder)).ToList(),
                db.ClubTags.Where(t => t.ClubId == c.Id).Select(t => t.Name).ToList()))
            .FirstAsync(ct);

        var courts = await cards.CourtCardsAsync(db.Courts.AsNoTracking().Where(c => c.ClubId == clubId && c.IsActive), 50, ct);
        var upcoming = await tournaments.UpcomingCardsAsync(6, null, clubId, ct);
        var viewerProfile = viewerUserId is int v ? await players.FindProfileIdAsync(v, ct) : null;
        var openMatches = await cards.OpenMatchCardsAsync(6, null, clubId, viewerProfile, ct);
        var reviews = await cards.ClubReviewsAsync(clubId, 5, ct);

        return ServiceResult<ClubStorefrontDto>.Success(new ClubStorefrontDto(header, courts, upcoming, openMatches, reviews));
    }
}
