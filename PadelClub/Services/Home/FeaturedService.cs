using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// ادمین تعیین می‌کند کدام باشگاه یا زمین در صفحه اصلی اول نمایش داده شود
public class FeaturedService(AppDbContext db)
{
    public async Task<ServiceResult<bool>> SetClubAsync(int clubId, bool featured, CancellationToken ct)
    {
        var club = await db.Clubs.FirstOrDefaultAsync(c => c.Id == clubId && c.IsActive, ct);
        if (club is null) return ServiceResult.Fail(404, "CLUB_NOT_FOUND", "باشگاه پیدا نشد");
        club.IsFeatured = featured;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    public async Task<ServiceResult<bool>> SetCourtAsync(int courtId, bool featured, CancellationToken ct)
    {
        var court = await db.Courts.FirstOrDefaultAsync(c => c.Id == courtId && c.IsActive, ct);
        if (court is null) return ServiceResult.Fail(404, "COURT_NOT_FOUND", "زمین پیدا نشد");
        court.IsFeatured = featured;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }
}
