using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

// پروفایل و هاب چندورزشه: آمار درست هر بازیکن، اولویت‌های ورزشی، نمای کلی مقاوم و پروفایل خصوصی 404
public class ProfileHubTests
{
    private static readonly DateTime Now = new(2027, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private static async Task<Match> SeedMatchAsync(TestAppDbContext db, int creatorProfileId, int guestProfileId, DateTime date)
    {
        var match = new Match
        {
            CreatorPlayerProfileId = creatorProfileId,
            Title = "مچ تستی",
            CostSplitType = MatchCostSplitType.Equal,
            TotalCost = 1_000_000m,
            Status = MatchStatus.Completed
        };
        match.Participants.Add(new MatchParticipant
        {
            PlayerProfileId = creatorProfileId, Status = MatchParticipantStatus.Accepted,
            JoinSource = MatchJoinSource.Creator, JoinedAt = Now
        });
        match.Participants.Add(new MatchParticipant
        {
            PlayerProfileId = guestProfileId, Status = MatchParticipantStatus.Accepted,
            JoinSource = MatchJoinSource.PublicSearch, JoinedAt = Now
        });
        db.Matches.Add(match);
        await db.SaveChangesAsync();
        return match;
    }

    private static MatchResult ResultFor(Match match, int winnerProfileId, int loserProfileId, int winnerTeam = 1)
    {
        var result = new MatchResult { MatchId = match.Id, WinnerTeam = winnerTeam, RecordedAt = Now };
        result.Players.Add(new MatchResultPlayer { PlayerProfileId = winnerProfileId, Team = winnerTeam, IsWinner = true });
        result.Players.Add(new MatchResultPlayer { PlayerProfileId = loserProfileId, Team = winnerTeam == 1 ? 2 : 1, IsWinner = false });
        result.Sets.Add(new MatchResultSet { SortOrder = 1, TeamA = 6, TeamB = 3 });
        return result;
    }

    [Fact]
    public async Task Match_statistics_are_per_player_and_streak_follows_recent_results()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var a = seed.PlayerAProfileId;
        var b = seed.PlayerBProfileId;

        // دو مچ: a هر دو را می‌برد
        var m1 = await SeedMatchAsync(db, a, b, Now.Date);
        db.MatchResults.Add(ResultFor(m1, a, b));
        var m2 = await SeedMatchAsync(db, b, a, Now.Date);
        db.MatchResults.Add(ResultFor(m2, a, b));
        await db.SaveChangesAsync();

        var statsA = await MatchStats.BuildAsync(db, a, CancellationToken.None);
        Assert.Equal(2, statsA.Played);
        Assert.Equal(2, statsA.Wins);
        Assert.Equal(0, statsA.Losses);
        Assert.Equal(100.0, statsA.WinRate);
        Assert.Equal(2, statsA.Streak); // دو برد پیاپی

        var statsB = await MatchStats.BuildAsync(db, b, CancellationToken.None);
        Assert.Equal(2, statsB.Played);
        Assert.Equal(0, statsB.Wins);
        Assert.Equal(2, statsB.Losses);
        Assert.Equal(0.0, statsB.WinRate);
        Assert.Equal(-2, statsB.Streak); // باخت پیاپی

        // باختِ قدیمی‌تر بعد از برد جدید، streak را نمی‌شکند
        db.MatchResults.RemoveRange(db.MatchResults);
        var m3 = await SeedMatchAsync(db, a, b, Now.Date);
        db.MatchResults.Add(ResultFor(m3, b, a)); // a می‌بازد (قدیمی‌ترین)
        var m4 = await SeedMatchAsync(db, b, a, Now.Date);
        db.MatchResults.Add(ResultFor(m4, a, b)); // a می‌برد
        await db.SaveChangesAsync();
        var statsMixed = await MatchStats.BuildAsync(db, a, CancellationToken.None);
        Assert.Equal(1, statsMixed.Streak);

        // بازیکن بدون نتیجه: آمار خالی بدون خطا
        var cUser = Seed.User(db, "09120000013", db.Cities.First(), db.Provinces.First());
        var c = new PlayerProfile { UserId = cUser.Id, Status = PlayerStatusEnum.Offline };
        db.PlayerProfiles.Add(c);
        await db.SaveChangesAsync();
        var empty = await MatchStats.BuildAsync(db, c.Id, CancellationToken.None);
        Assert.Equal(0, empty.Played);
        Assert.Equal(0, empty.Streak);
        Assert.Null(empty.WinRate);
    }

    [Fact]
    public async Task Sport_preferences_replace_validates_and_roundtrips()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var a = seed.PlayerAProfileId;
        var b = seed.PlayerBProfileId;

        db.Sports.Add(new Sport { Name = "Football", Slug = "football", DisplayOrder = 2 });
        await db.SaveChangesAsync();
        var sports = await db.Sports.OrderBy(s => s.Id).ToListAsync(); // [0]=پدل (پیش‌فرض Id=1)، [1]=فوتبال
        var service = new SportPreferenceService(db);

        // ورزش ناموجود: 400
        var invalid = await service.ReplaceAsync(seed.PlayerAProfileId,
            new UpdateSportsDto([new SportPreferenceInput(99999, PlayerSkillLevel.Advanced, null)]), CancellationToken.None);
        Assert.False(invalid.Ok);
        Assert.Equal(400, invalid.Status);
        Assert.Equal("INVALID_SPORT", invalid.Code);

        // ویژگی خارج از اسکیمای ورزش: 400
        var badAttr = await service.ReplaceAsync(seed.PlayerAProfileId,
            new UpdateSportsDto([new SportPreferenceInput(sports[0].Id, null,
                new Dictionary<string, JsonElement> { ["position"] = JsonDocument.Parse("\"goalkeeper\"").RootElement.Clone() })]),
            CancellationToken.None);
        Assert.Equal(400, badAttr.Status);
        Assert.Equal("INVALID_SPORT_ATTRIBUTE", badAttr.Code);

        // ورزش تکراری: 400
        var dup = await service.ReplaceAsync(seed.PlayerAProfileId,
            new UpdateSportsDto([new SportPreferenceInput(sports[0].Id, null, null), new SportPreferenceInput(sports[0].Id, null, null)]),
            CancellationToken.None);
        Assert.Equal(400, dup.Status);
        Assert.Equal("INVALID_SPORTS", dup.Code);

        // ذخیره معتبر + خواندن مجدد
        var hand = JsonDocument.Parse("\"left\"").RootElement.Clone();
        var saved = await service.ReplaceAsync(seed.PlayerAProfileId,
            new UpdateSportsDto([
                new SportPreferenceInput(sports[0].Id, PlayerSkillLevel.UpperIntermediate,
                    new Dictionary<string, JsonElement> { ["dominantHand"] = hand }),
                new SportPreferenceInput(sports[1].Id, PlayerSkillLevel.Beginner, null)
            ]), CancellationToken.None);
        Assert.True(saved.Ok);
        Assert.Equal(2, saved.Value!.Count);

        var read = await service.GetAsync(seed.PlayerAProfileId, CancellationToken.None);
        Assert.Equal(2, read.Count);
        var padel = read.Single(s => s.Slug == "padel");
        Assert.Equal(PlayerSkillLevel.UpperIntermediate, padel.SkillLevel);
        Assert.Equal("left", padel.Attributes["dominantHand"]);

        // جایگزینی: ورزش حذف‌شده دیگر نیست
        var replaced = await service.ReplaceAsync(seed.PlayerAProfileId,
            new UpdateSportsDto([new SportPreferenceInput(sports[1].Id, PlayerSkillLevel.Intermediate, null)]), CancellationToken.None);
        Assert.Single(replaced.Value!);
        Assert.Equal("football", replaced.Value![0].Slug);
    }

    [Fact]
    public async Task Sport_schema_lists_dynamic_attributes_per_sport()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        db.Sports.Add(new Sport { Name = "Chess", Slug = "chess", DisplayOrder = 2 });
        await db.SaveChangesAsync();

        var service = new SportPreferenceService(db);
        var schema = await service.SchemasAsync(CancellationToken.None);
        Assert.Equal(2, schema.Count);
        var padel = schema.Single(s => s.Slug == "padel");
        Assert.Contains(padel.Attributes, a => a.Key == "dominantHand");
        Assert.Contains(padel.Attributes, a => a.Key == "preferredSide");
        var chess = schema.Single(s => s.Slug == "chess");
        Assert.Empty(chess.Attributes); // ورزش بدون اسکیمای سفارشی: فقط سطح مهارت
    }

    [Fact]
    public async Task Overview_of_empty_account_uses_safe_defaults()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger<ProfileHubService>.Instance;
        var hub = new ProfileHubService(db, new SportPreferenceService(db), logger);

        var overview = await hub.OverviewAsync(db.Users.First(u => u.Mobile == "09120000011").Id, seed.PlayerAProfileId, CancellationToken.None);
        Assert.NotNull(overview);
        Assert.Equal(0, overview!.MatchesCount);
        Assert.Equal(0, overview.WinsCount);
        Assert.Null(overview.WinRate);
        Assert.Equal(0m, overview.WalletBalance);
        Assert.Equal(0, overview.NotificationsCount);
        Assert.Equal(0, overview.FollowersCount);
        Assert.Equal(0, overview.FollowingCount);
        Assert.Empty(overview.Sports);
        Assert.Empty(overview.UnavailableModules); // هیچ ماژول اختیاری‌ای شکست نخورده
        Assert.False(overview.IsCoach);
    }

    [Fact]
    public async Task Overview_counts_wallet_notifications_and_matches()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);
        var a = seed.PlayerAProfileId;
        var b = seed.PlayerBProfileId;
        var profileA = await db.PlayerProfiles.FirstAsync(p => p.Id == a);

        db.Wallets.Add(new Wallet { UserId = profileA.UserId, Balance = 250_000m, RowVersion = new byte[8], CreatedAt = Now });
        db.Notifications.Add(new Notification
        {
            UserId = profileA.UserId, Type = NotificationType.System, Channels = NotificationChannel.InApp,
            Title = "سلام", Body = "خوش آمدید", CreatedAt = Now, IsActive = true
        });
        db.Notifications.Add(new Notification
        {
            UserId = profileA.UserId, Type = NotificationType.System, Channels = NotificationChannel.InApp,
            Title = "خوانده", Body = "-", CreatedAt = Now, ReadAt = Now, IsActive = true
        });
        var m = await SeedMatchAsync(db, a, b, Now.Date);
        db.MatchResults.Add(ResultFor(m, a, b));
        await db.SaveChangesAsync();

        var hub = new ProfileHubService(db, new SportPreferenceService(db),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ProfileHubService>.Instance);
        var overview = await hub.OverviewAsync(profileA.UserId, a, CancellationToken.None);
        Assert.Equal(1, overview!.MatchesCount);
        Assert.Equal(1, overview.WinsCount);
        Assert.Equal(100.0, overview.WinRate);
        Assert.Equal(250_000m, overview.WalletBalance);
        Assert.Equal(1, overview.NotificationsCount); // فقط خوانده‌نشده‌ها
    }

    [Fact]
    public async Task Private_profile_of_non_follower_returns_safe_shell()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new TestClock();
        var profiles = new SocialProfileService(db, clock);
        var seed = Seed.Club(db, Now.Date);
        var a = seed.PlayerAProfileId;
        var b = seed.PlayerBProfileId;

        var target = await db.PlayerProfiles.FirstAsync(p => p.Id == b);
        target.IsPrivate = true;
        await db.SaveChangesAsync();

        target.Description = "Private biography";
        await db.SaveChangesAsync();
        var shell = await profiles.GetPublicProfileAsync(a, b, CancellationToken.None);
        Assert.True(shell.Ok);
        Assert.True(shell.Value!.IsPrivate);
        var json = JsonSerializer.SerializeToElement(shell.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(new[] { "avatarUrl", "displayName", "isFollowedBy", "isFollowing", "isPrivate", "profileId", "username" },
            json.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray());
        var missing = await profiles.GetPublicProfileAsync(a, int.MaxValue, CancellationToken.None);
        Assert.False(missing.Ok);
        Assert.Equal(404, missing.Status);

        // خودِ کاربر: پروفایل خودش را می‌بیند
        var self = await profiles.GetPublicProfileAsync(b, b, CancellationToken.None);
        Assert.True(self.Ok);
    }

    [Fact]
    public async Task Sport_preference_tables_and_unique_indexes_exist_in_migration()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var seed = Seed.Club(db, Now.Date);

        db.PlayerSportPreferences.Add(new PlayerSportPreference
        {
            PlayerProfileId = seed.PlayerAProfileId, SportId = 1,
            SkillLevel = PlayerSkillLevel.Intermediate, AttributesJson = "{}"
        });
        await db.SaveChangesAsync();

        // ایندکس یکتا: همان ورزش دوباره ذخیره نمی‌شود
        db.PlayerSportPreferences.Add(new PlayerSportPreference
        {
            PlayerProfileId = seed.PlayerAProfileId, SportId = 1
        });
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    private sealed class TestClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(Now);
    }
}
