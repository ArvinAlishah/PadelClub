using Microsoft.Extensions.Caching.Memory;

namespace PadelClub.Services;

// داده‌ی صفحه اصلی؛ نتیجه‌ی عمومی (بدون کاربر) ۶۰ ثانیه کش می‌شود
public class HomeService(CardQueryService cards, TournamentQueryService tournaments, PlayerProfileService players, IMemoryCache cache)
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);

    public Task<HomeDto> GetHomeAsync(int? cityId, int count, CancellationToken ct)
        => GetHomeAsync(cityId, null, count, ct);

    public Task<HomeDto> GetHomeAsync(int? cityId, int? sportId, int count, CancellationToken ct)
    {
        count = Paging.Clamp(count);
        return Cached($"home:{cityId}:{sportId}:{count}", async () => new HomeDto(
            await cards.CourtCardsAsync(cards.PublicCourts(cityId, sportId), count, CancellationToken.None),
            await cards.ClubCardsAsync(cards.PublicClubs(cityId, sportId), count, CancellationToken.None),
            await cards.OpenMatchCardsAsync(count, cityId, null, null, CancellationToken.None),
            await tournaments.UpcomingCardsAsync(6, cityId, null, CancellationToken.None)));
    }

    public Task<List<CourtCardDto>> GetCourtsAsync(int? cityId, int count, CancellationToken ct)
        => GetCourtsAsync(cityId, null, count, ct);

    public Task<List<CourtCardDto>> GetCourtsAsync(int? cityId, int? sportId, int count, CancellationToken ct)
    {
        count = Paging.Clamp(count);
        return Cached($"home-courts:{cityId}:{sportId}:{count}",
            () => cards.CourtCardsAsync(cards.PublicCourts(cityId, sportId), count, CancellationToken.None));
    }

    public Task<List<ClubCardDto>> GetClubsAsync(int? cityId, int count, CancellationToken ct)
        => GetClubsAsync(cityId, null, count, ct);

    public Task<List<ClubCardDto>> GetClubsAsync(int? cityId, int? sportId, int count, CancellationToken ct)
    {
        count = Paging.Clamp(count);
        return Cached($"home-clubs:{cityId}:{sportId}:{count}",
            () => cards.ClubCardsAsync(cards.PublicClubs(cityId, sportId), count, CancellationToken.None));
    }

    // اگر کاربر وارد شده باشد بازی خودش و بازی‌های بلاک‌شده حذف می‌شود، پس کش نمی‌شود
    public async Task<List<OpenMatchCardDto>> GetOpenMatchesAsync(int? cityId, int count, int? viewerUserId, CancellationToken ct)
    {
        count = Paging.Clamp(count);
        if (viewerUserId is not int userId)
            return await Cached($"home-matches:{cityId}:{count}", () => cards.OpenMatchCardsAsync(count, cityId, null, null, CancellationToken.None));

        var profileId = await players.FindProfileIdAsync(userId, ct);
        return await cards.OpenMatchCardsAsync(count, cityId, null, profileId, ct);
    }

    private async Task<T> Cached<T>(string key, Func<Task<T>> factory)
        => (await cache.GetOrCreateAsync(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheTtl;
            return factory();
        }))!;
}
