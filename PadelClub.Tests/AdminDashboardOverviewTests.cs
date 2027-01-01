using Microsoft.EntityFrameworkCore;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

public class AdminDashboardOverviewTests
{
    [Fact]
    public async Task Overview_aggregates_real_data_and_uses_tehran_day_buckets()
    {
        var now = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, now.UtcDateTime.Date);
        var city = await db.Cities.AsNoTracking().FirstAsync();
        var ownerUser = await db.Users.AsNoTracking().FirstAsync(u => u.Mobile == "09120000000");
        var owner = await db.RentalOwnerProfiles.AsNoTracking().FirstAsync(o => o.UserId == ownerUser.Id);

        var newUser = new User
        {
            Mobile = "09120009999",
            Name = "New",
            LastName = "Player",
            PasswordHash = "x",
            CityId = city.Id,
            ProvinceId = city.ProvinceId,
            CreatedAt = now.UtcDateTime.AddHours(-2)
        };
        db.Users.Add(newUser);
        var secondOwnerProfile = new RentalOwnerProfile
        {
            User = newUser,
            BusinessName = "Second Club"
        };
        db.RentalOwnerProfiles.Add(secondOwnerProfile);
        db.Clubs.Add(new Club
        {
            RentalOwnerProfile = secondOwnerProfile,
            Name = "Pending Club",
            Status = ClubStatus.PendingReview,
            CityId = city.Id,
            EstablishmentYear = 1402,
            IsActive = true
        });
        await db.SaveChangesAsync();

        var service = new AdminDashboardService(db, new FixedTimeProvider(now));
        var overview = await service.GetOverviewAsync(7, CancellationToken.None);

        Assert.Equal(7, overview.PeriodDays);
        Assert.Equal(now.UtcDateTime, overview.LastUpdatedAt);
        Assert.Equal(1, overview.Users.NewInPeriod);
        Assert.Equal(2, overview.Clubs.Total);
        Assert.Equal(1, overview.Clubs.Approved);
        Assert.Equal(1, overview.Clubs.Pending);
        Assert.Contains(overview.PendingActions, a => a.Key == "clubs.pending" && a.Count == 1);
        var day = Assert.Single(overview.Trends, t => t.NewUsers == 1);
        Assert.Equal(new DateOnly(2026, 6, 1), day.Date);
        Assert.Contains(overview.RecentActivities, a => a.Kind == "user" && a.Subtitle.Contains("New Player"));
        Assert.Equal(7, overview.Trends.Count);
    }

    [Fact]
    public async Task Overview_falls_back_to_thirty_days_for_unsupported_period()
    {
        var now = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        using var fixture = new TestDb();
        await using var db = fixture.Create();

        var service = new AdminDashboardService(db, new FixedTimeProvider(now));
        var overview = await service.GetOverviewAsync(365, CancellationToken.None);

        Assert.Equal(30, overview.PeriodDays);
        Assert.Equal(30, overview.Trends.Count);
        Assert.Empty(overview.PendingActions);
    }
}
