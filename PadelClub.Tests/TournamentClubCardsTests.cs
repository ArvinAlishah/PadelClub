using Microsoft.EntityFrameworkCore;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

public sealed class TournamentClubCardsTests
{
    [Fact]
    public async Task Club_cards_include_upcoming_ongoing_and_recently_completed_tournaments()
    {
        var now = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var club = Seed.Club(db, now.UtcDateTime.Date);

        db.Tournaments.AddRange(
            NewTournament(club.ClubId, "در حال برگزاری", TournamentStatus.InProgress,
                now.UtcDateTime.AddDays(-1), now.UtcDateTime.AddDays(1)),
            NewTournament(club.ClubId, "پیش‌رو", TournamentStatus.RegistrationOpen,
                now.UtcDateTime.AddDays(4), now.UtcDateTime.AddDays(5)),
            NewTournament(club.ClubId, "پایان‌یافته اخیر", TournamentStatus.Completed,
                now.UtcDateTime.AddDays(-7), now.UtcDateTime.AddDays(-5)),
            NewTournament(club.ClubId, "قدیمی", TournamentStatus.Completed,
                now.UtcDateTime.AddDays(-45), now.UtcDateTime.AddDays(-40)),
            NewTournament(club.ClubId, "پیش‌نویس", TournamentStatus.Draft,
                now.UtcDateTime.AddDays(8), now.UtcDateTime.AddDays(9)),
            NewTournament(club.ClubId, "لغوشده", TournamentStatus.Cancelled,
                now.UtcDateTime.AddDays(8), now.UtcDateTime.AddDays(9)));
        await db.SaveChangesAsync();

        var service = new TournamentQueryService(db, null!, null!, new TournamentCardsClock(now));
        var cards = await service.ClubCardsAsync(8, club.ClubId, CancellationToken.None);

        Assert.Equal(
            new[] { "در حال برگزاری", "پیش‌رو", "پایان‌یافته اخیر" },
            cards.Select(x => x.Title).ToArray());
    }

    private static Tournament NewTournament(int clubId, string title, TournamentStatus status, DateTime start, DateTime end)
        => new()
        {
            ClubId = clubId,
            Title = title,
            Format = TournamentFormat.SingleElimination,
            Status = status,
            StartDate = start,
            EndDate = end,
            RegistrationDeadline = start.AddDays(-1),
            MinTeams = 2,
            MaxTeams = 8,
            CreatedAt = DateTime.UtcNow
        };

    private sealed class TournamentCardsClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
