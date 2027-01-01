using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Services;

public class FavoriteService(AppDbContext db, TimeProvider clock)
{
    public async Task<Paged<FavoriteDto>> ListAsync(
        int profileId, string? type, PageQueryDto page, CancellationToken ct = default)
    {
        var query = db.PlayerFavorites.AsNoTracking().Where(f => f.PlayerProfileId == profileId);
        if (type == "club") query = query.Where(f => f.ClubId != null);
        else if (type == "court") query = query.Where(f => f.CourtId != null);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(f => f.CreatedAt).ThenByDescending(f => f.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(f => new FavoriteDto(
                f.Id,
                f.ClubId != null ? "club" : "court",
                f.ClubId,
                f.ClubId != null ? f.Club!.Name : null,
                f.CourtId,
                f.CourtId != null ? f.Court!.Name : null,
                f.CreatedAt))
            .ToListAsync(ct);

        return new Paged<FavoriteDto>(items, page.Page, page.PageSize, total);
    }

    public async Task<ServiceResult<bool>> AddClubAsync(int profileId, int clubId, CancellationToken ct = default)
    {
        var clubExists = await db.Clubs.AsNoTracking().AnyAsync(c => c.Id == clubId && c.IsActive, ct);
        if (!clubExists) return ServiceResult<bool>.Fail(404, "CLUB_NOT_FOUND", "باشگاه یافت نشد");

        return await AddAsync(profileId, f => f.ClubId == clubId,
            () => new PlayerFavorite { PlayerProfileId = profileId, ClubId = clubId, CreatedAt = clock.GetUtcNow().UtcDateTime }, ct);
    }

    public async Task<ServiceResult<bool>> AddCourtAsync(int profileId, int courtId, CancellationToken ct = default)
    {
        var courtExists = await db.Courts.AsNoTracking().AnyAsync(c => c.Id == courtId && c.IsActive, ct);
        if (!courtExists) return ServiceResult<bool>.Fail(404, "COURT_NOT_FOUND", "زمین یافت نشد");

        return await AddAsync(profileId, f => f.CourtId == courtId,
            () => new PlayerFavorite { PlayerProfileId = profileId, CourtId = courtId, CreatedAt = clock.GetUtcNow().UtcDateTime }, ct);
    }

    // PUT idempotent: اگر از قبل ثبت شده باشد دوباره ثبت نمی‌شود
    private async Task<ServiceResult<bool>> AddAsync(int profileId, System.Linq.Expressions.Expression<Func<PlayerFavorite, bool>> match,
        Func<PlayerFavorite> create, CancellationToken ct)
    {
        var exists = await db.PlayerFavorites.AsNoTracking()
            .AnyAsync(match, ct);
        if (exists) return ServiceResult.Done();

        db.PlayerFavorites.Add(create());
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // رقابت همزمانی: ردیف از قبل توسط درخواست دیگر ثبت شده؛ نتیجه همان PUT idempotent است
        }

        return ServiceResult.Done();
    }

    // DELETE idempotent: حذفِ چیزی که وجود ندارد هم موفق است
    public async Task<ServiceResult<bool>> RemoveClubAsync(int profileId, int clubId, CancellationToken ct = default)
        => await RemoveAsync(profileId, f => f.ClubId == clubId, ct);

    public async Task<ServiceResult<bool>> RemoveCourtAsync(int profileId, int courtId, CancellationToken ct = default)
        => await RemoveAsync(profileId, f => f.CourtId == courtId, ct);

    private async Task<ServiceResult<bool>> RemoveAsync(int profileId, System.Linq.Expressions.Expression<Func<PlayerFavorite, bool>> match, CancellationToken ct)
    {
        var rows = await db.PlayerFavorites
            .Where(f => f.PlayerProfileId == profileId)
            .Where(match)
            .ToListAsync(ct);
        if (rows.Count > 0)
        {
            db.PlayerFavorites.RemoveRange(rows);
            await db.SaveChangesAsync(ct);
        }

        return ServiceResult.Done();
    }
}
