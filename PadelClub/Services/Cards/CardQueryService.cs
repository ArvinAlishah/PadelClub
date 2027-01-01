using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// کوئری‌های مشترک کارت‌ها (زمین، باشگاه، بازی باز، نظرات) برای صفحه اصلی و غرفه باشگاه
public class CardQueryService(AppDbContext db, TimeProvider time)
{
    public IQueryable<Court> PublicCourts(int? cityId = null, int? sportId = null)
    {
        var query = db.Courts.AsNoTracking()
            .Where(c => c.IsActive && c.Sport.IsActive && c.Club.IsActive && c.Club.Status == ClubStatus.Approved);
        if (cityId is int city) query = query.Where(c => c.Club.CityId == city);
        if (sportId is int sport) query = query.Where(c => c.SportId == sport);
        return query;
    }

    public IQueryable<Club> PublicClubs(int? cityId = null, int? sportId = null)
    {
        var query = db.Clubs.AsNoTracking().Where(c => c.IsActive && c.Status == ClubStatus.Approved);
        if (cityId is int city) query = query.Where(c => c.CityId == city);
        if (sportId is int sport)
            query = query.Where(c => c.Courts.Any(x => x.IsActive && x.SportId == sport && x.Sport.IsActive));
        return query;
    }

    // ویژه‌ها اول، بعد بهترین امتیاز
    public async Task<List<CourtCardDto>> CourtCardsAsync(IQueryable<Court> query, int take, CancellationToken ct)
        => await query
            .OrderByDescending(c => c.IsFeatured).ThenByDescending(c => c.AverageRating)
            .ThenByDescending(c => c.RatingCount).ThenByDescending(c => c.Id)
            .Take(take)
            .Select(c => new CourtCardDto(c.Id, c.Name, c.ClubId, c.Club.Name, c.Club.City.Name,
                c.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageUrl).FirstOrDefault(),
                c.HourlyRate,
                c.Reviews.Where(r => r.IsActive && r.Status == ReviewStatus.Approved).Select(r => (double?)r.Rating).Average() ?? 0,
                c.Reviews.Count(r => r.IsActive && r.Status == ReviewStatus.Approved),
                c.Features, c.IsFeatured, c.SportId, c.Sport.Name, c.IsIndoor))
            .ToListAsync(ct);

    public async Task<List<ClubCardDto>> ClubCardsAsync(IQueryable<Club> query, int take, CancellationToken ct)
        => await query
            .OrderByDescending(c => c.IsFeatured).ThenByDescending(c => c.AverageRating)
            .ThenByDescending(c => c.RatingCount).ThenByDescending(c => c.Id)
            .Take(take)
            .Select(c => new ClubCardDto(c.Id, c.Name, c.City.Name,
                c.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageUrl).FirstOrDefault(),
                c.Reviews.Where(r => r.IsActive && r.Status == ReviewStatus.Approved).Select(r => (double?)r.Rating).Average() ?? 0,
                c.Reviews.Count(r => r.IsActive && r.Status == ReviewStatus.Approved),
                c.Courts.Count(x => x.IsActive),
                c.Courts.Where(x => x.IsActive).Min(x => (decimal?)x.HourlyRate),
                db.ClubTags.Where(t => t.ClubId == c.Id).Select(t => t.Name).Take(4).ToList(), c.IsFeatured))
            .ToListAsync(ct);

    // بازی‌های باز عمومی که هنوز جای خالی دارند و شروعشان نگذشته؛ نزدیک‌ترین زمان اول
    public async Task<List<OpenMatchCardDto>> OpenMatchCardsAsync(int take, int? cityId, int? clubId, int? viewerProfileId, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;

        var query = db.Matches.AsNoTracking().Where(m => m.IsActive
            && m.Visibility == MatchVisibility.Public && m.Status == MatchStatus.Recruiting
            && (m.PreferredStartAt == null || m.PreferredStartAt > now)
            && m.Participants.Count(p => p.Status == MatchParticipantStatus.Accepted)
                < (m.MaxPlayers < 1 + m.RequiredPlayersCount ? m.MaxPlayers : 1 + m.RequiredPlayersCount));

        if (cityId is int city) query = query.Where(m => m.CityId == city);
        if (clubId is int club) query = query.Where(m => m.ClubId == club);

        if (viewerProfileId is int me)
        {
            // بازی خودم و بازی کسی که بلاک کرده‌ام یا من را بلاک کرده نمایش داده نشود
            query = query.Where(m => m.CreatorPlayerProfileId != me
                && !db.PlayerBlocks.Any(b => (b.BlockerProfileId == me && b.BlockedProfileId == m.CreatorPlayerProfileId)
                                          || (b.BlockerProfileId == m.CreatorPlayerProfileId && b.BlockedProfileId == me)));
        }

        var rows = await query
            .OrderBy(m => m.PreferredStartAt == null).ThenBy(m => m.PreferredStartAt)
            .Take(take)
            .Select(m => new
            {
                m.Id, m.Title, m.PreferredStartAt, m.PreferredEndAt, m.CityId,
                CityName = m.City != null ? m.City.Name : null,
                m.ClubId,
                ClubName = m.Club != null ? m.Club.Name : null,
                m.MaxPlayers, m.RequiredPlayersCount, m.TotalCost, m.CostSplitType,
                Accepted = m.Participants.Count(p => p.Status == MatchParticipantStatus.Accepted),
                MinSkill = m.Rule == null ? null : m.Rule.MinSkillLevel,
                MaxSkill = m.Rule == null ? null : m.Rule.MaxSkillLevel,
                Gender = m.Rule == null ? null : m.Rule.RequiredGender,
                CreatorName = m.CreatorPlayerProfile.User.Name + " " + m.CreatorPlayerProfile.User.LastName,
                CreatorAvatar = m.CreatorPlayerProfile.AvatarUrl,
                CreatorAvatarUpdatedAt = m.CreatorPlayerProfile.AvatarUpdatedAt,
                CreatorImages = m.CreatorPlayerProfile.ProfileImage,
                CreatorRating = m.CreatorPlayerProfile.RatingAverage,
                Avatars = m.Participants.Where(p => p.Status == MatchParticipantStatus.Accepted)
                    .OrderBy(p => p.JoinedAt).Take(4)
                    .Select(p => new { p.PlayerProfile.AvatarUrl, p.PlayerProfile.AvatarUpdatedAt, p.PlayerProfile.ProfileImage }).ToList(),
            })
            .ToListAsync(ct);

        return rows.Select(r =>
        {
            var capacity = r.MaxPlayers < 1 + r.RequiredPlayersCount ? r.MaxPlayers : 1 + r.RequiredPlayersCount;
            return new OpenMatchCardDto(r.Id, r.Title, r.PreferredStartAt, r.PreferredEndAt, r.CityId, r.CityName,
                r.ClubId, r.ClubName, capacity, r.Accepted, capacity - r.Accepted,
                PricePerPlayer(r.CostSplitType, r.TotalCost, capacity), r.CostSplitType, r.MinSkill, r.MaxSkill, r.Gender,
                r.CreatorName, Avatar(r.CreatorAvatar, r.CreatorAvatarUpdatedAt, r.CreatorImages), r.CreatorRating,
                r.Avatars.Select(a => Avatar(a.AvatarUrl, a.AvatarUpdatedAt, a.ProfileImage)).OfType<string>().ToList());
        }).ToList();
    }

    public async Task<List<ReviewDto>> ClubReviewsAsync(int clubId, int take, CancellationToken ct)
    {
        var rows = await db.ClubReviews.AsNoTracking()
            .Where(r => r.ClubId == clubId && r.IsActive && r.Status == ReviewStatus.Approved)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(take)
            .Select(r => new
            {
                Name = r.PlayerProfile != null ? r.PlayerProfile.User.Name + " " + r.PlayerProfile.User.LastName : r.AuthorName,
                AvatarUrl = r.PlayerProfile != null ? r.PlayerProfile.AvatarUrl : null,
                AvatarUpdatedAt = r.PlayerProfile != null ? r.PlayerProfile.AvatarUpdatedAt : null,
                Images = r.PlayerProfile != null ? r.PlayerProfile.ProfileImage : null,
                r.Rating, r.Comment
            })
            .ToListAsync(ct);
        return rows.Select(r => new ReviewDto(r.Name, Avatar(r.AvatarUrl, r.AvatarUpdatedAt, r.Images), r.Rating, r.Comment)).ToList();
    }

    public async Task<List<ReviewDto>> CourtReviewsAsync(int courtId, int take, CancellationToken ct)
    {
        var rows = await db.CourtReviews.AsNoTracking()
            .Where(r => r.CourtId == courtId && r.IsActive && r.Status == ReviewStatus.Approved)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(take)
            .Select(r => new
            {
                Name = r.PlayerProfile != null ? r.PlayerProfile.User.Name + " " + r.PlayerProfile.User.LastName : r.AuthorName,
                AvatarUrl = r.PlayerProfile != null ? r.PlayerProfile.AvatarUrl : null,
                AvatarUpdatedAt = r.PlayerProfile != null ? r.PlayerProfile.AvatarUpdatedAt : null,
                Images = r.PlayerProfile != null ? r.PlayerProfile.ProfileImage : null,
                r.Rating, r.Comment
            })
            .ToListAsync(ct);
        return rows.Select(r => new ReviewDto(r.Name, Avatar(r.AvatarUrl, r.AvatarUpdatedAt, r.Images), r.Rating, r.Comment)).ToList();
    }

    // تقسیم مساوی: سهم هر بازیکن؛ پرداخت کامل توسط سازنده: ۰؛ دلخواه: نامشخص
    private static decimal? PricePerPlayer(MatchCostSplitType type, decimal total, int capacity)
        => type switch
        {
            MatchCostSplitType.Equal when total > 0 => MatchMath.EqualShares(total, capacity).Others,
            MatchCostSplitType.CreatorPays => 0m,
            _ => null,
        };

    // عکس اصلی بازیکن: اول آواتار، بعد اولین عکس پروفایل
    public static string? Avatar(string? avatarUrl, DateTimeOffset? avatarUpdatedAt, List<string>? images)
        => !string.IsNullOrWhiteSpace(avatarUrl)
            ? AvatarUrls.Versioned(avatarUrl, avatarUpdatedAt)
            : images?.FirstOrDefault();

    public static string? Avatar(string? avatarUrl, List<string>? images)
        => !string.IsNullOrWhiteSpace(avatarUrl) ? avatarUrl : images?.FirstOrDefault();
}
