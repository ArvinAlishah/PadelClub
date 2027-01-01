using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Enums;

namespace PadelClub.Services;

public class ProfileHubService(AppDbContext db, SportPreferenceService sports, ILogger<ProfileHubService> logger)
{
    public async Task<(int MatchesCount, MatchStats.StatsDto Stats)> StatisticsAsync(int profileId, int? sportId, CancellationToken ct)
    {
        var matches = db.Matches.AsNoTracking().Where(m => m.CreatorPlayerProfileId == profileId ||
            m.Participants.Any(p => p.PlayerProfileId == profileId));
        if (sportId.HasValue) matches = matches.Where(m => m.CourtBooking != null && m.CourtBooking.CourtTimeSlot.Court.SportId == sportId);
        var count = await matches.CountAsync(ct);
        return (count, await MatchStats.BuildAsync(db, profileId, ct, sportId));
    }

    public async Task<HubOverviewDto?> OverviewAsync(int userId, int profileId, CancellationToken ct)
    {
        var row = await db.PlayerProfiles.AsNoTracking().Where(p => p.Id == profileId && p.UserId == userId)
            .Select(p => new { p.UserId, p.Id, p.Username, p.AvatarUrl, p.AvatarUpdatedAt, p.Description,
                Name = p.User.Name + " " + p.User.LastName, City = p.User.City.Name, Province = p.User.Province.Name,
                p.User.CreatedAt }).FirstOrDefaultAsync(ct);
        if (row is null) return null;
        var missing = new List<string>();
        async Task<T> Optional<T>(string module, Func<Task<T>> query, T fallback)
        {
            try { return await query(); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Profile overview module {Module} unavailable for user {UserId}", module, userId);
                missing.Add(module);
                return fallback;
            }
        }
        var preferences = await Optional("sports", () => sports.GetAsync(profileId, ct), new List<SportPreferenceDto>());
        var followers = await Optional("followers", () => db.PlayerFollows.CountAsync(f => f.FollowingProfileId == profileId && f.Status == FollowStatus.Accepted, ct), 0);
        var following = await Optional("following", () => db.PlayerFollows.CountAsync(f => f.FollowerProfileId == profileId && f.Status == FollowStatus.Accepted, ct), 0);
        var stats = await Optional("statistics", async () => (await StatisticsAsync(profileId, null, ct)).Stats,
            new MatchStats.StatsDto(0, 0, 0, null, 0, new List<MatchStats.RecentResultDto>()));
        var balance = await Optional("wallet", () => db.Wallets.Where(w => w.UserId == userId).Select(w => w.Balance).FirstOrDefaultAsync(ct), 0m);
        var notifications = await Optional("notifications", () => db.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, ct), 0);
        var isCoach = await Optional("role", () => db.Coaches.AnyAsync(c => c.UserId == userId, ct), false);
        return new(userId, profileId, row.Name, row.Username, AvatarUrls.Versioned(row.AvatarUrl, row.AvatarUpdatedAt),
            row.Description, isCoach, row.City, row.Province, row.CreatedAt ?? DateTime.UnixEpoch,
            followers, following, stats.Played, stats.Wins, stats.WinRate, preferences, balance, notifications, missing);
    }

    public async Task<ProfileHeaderSummaryDto?> HeaderSummaryAsync(int userId, int profileId, CancellationToken ct)
    {
        var row = await db.PlayerProfiles.AsNoTracking().Where(p => p.Id == profileId && p.UserId == userId)
            .Select(p => new { p.Username, p.IsPrivate, p.AvatarUrl, p.AvatarUpdatedAt,
                Name = p.User.Name + " " + p.User.LastName, City = p.User.City.Name }).FirstOrDefaultAsync(ct);
        if (row is null) return null;
        var bookings = await db.CourtBookings.CountAsync(b => b.BookerPlayerProfileId == profileId, ct);
        var activities = await db.TournamentTeams.CountAsync(t => t.Player1ProfileId == profileId || t.Player2ProfileId == profileId, ct);
        var friends = await db.PlayerFriendships.CountAsync(f => f.Status == FriendshipStatus.Accepted &&
            (f.Player1ProfileId == profileId || f.Player2ProfileId == profileId), ct);
        return new(profileId, userId, row.Name, row.Username, row.City,
            AvatarUrls.Versioned(row.AvatarUrl, row.AvatarUpdatedAt), row.IsPrivate, bookings, activities, friends);
    }
}
