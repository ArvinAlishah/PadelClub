using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// خواندن تورنمنت‌ها: کارت‌ها، جستجو و صفحه جزئیات (تیم‌ها، جدول بازی‌ها و رده‌بندی)
public class TournamentQueryService(AppDbContext db, ClubAccessService access, PlayerProfileService players, TimeProvider time)
{
    private static readonly TournamentStatus[] PublicStatuses =
        { TournamentStatus.RegistrationOpen, TournamentStatus.RegistrationClosed, TournamentStatus.InProgress, TournamentStatus.Completed };

    private static readonly TournamentTeamStatus[] ActiveTeams =
        { TournamentTeamStatus.PendingPartner, TournamentTeamStatus.Registered };

    private static readonly Expression<Func<Tournament, TournamentCardDto>> ToCard = t => new TournamentCardDto(
        t.Id, t.ClubId, t.Club.Name, t.Club.City.Name, t.Title, t.BannerUrl, t.Format, t.Status, t.StartDate, t.EndDate,
        t.RegistrationDeadline, t.EntryFee, t.PrizeDescription,
        t.Teams.Count(x => x.Status == TournamentTeamStatus.PendingPartner || x.Status == TournamentTeamStatus.Registered),
        t.MaxTeams, t.RequiredGender, t.MinSkillLevel, t.MaxSkillLevel);

    // تورنمنت‌های پیش‌رو برای صفحه اصلی و غرفه باشگاه
    public async Task<List<TournamentCardDto>> UpcomingCardsAsync(int take, int? cityId, int? clubId, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var query = db.Tournaments.AsNoTracking().Where(t => t.IsActive && t.Club.IsActive
            && (t.Status == TournamentStatus.RegistrationOpen || t.Status == TournamentStatus.RegistrationClosed) && t.StartDate > now);
        if (cityId is int city) query = query.Where(t => t.Club.CityId == city);
        if (clubId is int club) query = query.Where(t => t.ClubId == club);
        return await query.OrderBy(t => t.StartDate).Take(take).Select(ToCard).ToListAsync(ct);
    }

    // غرفه باشگاه: تورنمنت‌های در حال برگزاری، پیش‌رو و پایان‌یافته در ۳۰ روز اخیر
    public async Task<List<TournamentCardDto>> ClubCardsAsync(int take, int clubId, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var cutoff = now.AddDays(-30);
        return await db.Tournaments.AsNoTracking()
            .Where(t => t.IsActive && t.ClubId == clubId && (
                t.Status == TournamentStatus.InProgress
                || (t.StartDate > now && (t.Status == TournamentStatus.RegistrationOpen || t.Status == TournamentStatus.RegistrationClosed))
                || (t.Status == TournamentStatus.Completed && t.EndDate >= cutoff)))
            .OrderBy(t => t.Status == TournamentStatus.InProgress ? 0 : t.StartDate > now ? 1 : 2)
            .ThenBy(t => t.StartDate)
            .Take(take).Select(ToCard).ToListAsync(ct);
    }

    public async Task<PagedResult<TournamentCardDto>> SearchAsync(TournamentSearchQuery q, CancellationToken ct)
    {
        var (page, size) = Paging.Normalize(q.Page, q.PageSize);
        var query = db.Tournaments.AsNoTracking().Where(t => t.IsActive && t.Club.IsActive && PublicStatuses.Contains(t.Status));

        if (q.CityId is int city) query = query.Where(t => t.Club.CityId == city);
        if (q.ClubId is int club) query = query.Where(t => t.ClubId == club);
        if (q.Status is TournamentStatus status) query = query.Where(t => t.Status == status);
        if (!string.IsNullOrWhiteSpace(q.Q)) { var term = q.Q.Trim(); query = query.Where(t => t.Title.Contains(term)); }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(t => t.StartDate).Skip((page - 1) * size).Take(size).Select(ToCard).ToListAsync(ct);
        return new PagedResult<TournamentCardDto>(items, total, page, size);
    }

    // تورنمنت‌هایی که من در یک تیمشان هستم
    public async Task<List<TournamentCardDto>> MineAsync(int userId, CancellationToken ct)
    {
        var profileId = await players.FindProfileIdAsync(userId, ct);
        if (profileId is not int me) return new List<TournamentCardDto>();

        return await db.Tournaments.AsNoTracking()
            .Where(t => t.IsActive && t.Teams.Any(x => ActiveTeams.Contains(x.Status)
                                                       && (x.Player1ProfileId == me || x.Player2ProfileId == me)))
            .OrderByDescending(t => t.StartDate).Select(ToCard).ToListAsync(ct);
    }

    public async Task<ServiceResult<TournamentDetailDto>> GetDetailAsync(int id, int? viewerUserId, bool isAdmin, CancellationToken ct)
    {
        if (!await db.Tournaments.AsNoTracking().AnyAsync(t => t.Id == id && t.IsActive, ct))
            return ServiceResult<TournamentDetailDto>.Fail(404, "TOURNAMENT_NOT_FOUND", "تورنمنت پیدا نشد");

        var meta = await db.Tournaments.AsNoTracking().Where(t => t.Id == id)
            .Select(t => new { t.ClubId, t.Status, t.Format, t.Description, t.CancelReason }).FirstAsync(ct);
        var card = await db.Tournaments.AsNoTracking().Where(t => t.Id == id).Select(ToCard).FirstAsync(ct);

        var canManage = viewerUserId is int uid && await access.CanManageAsync(meta.ClubId, uid, isAdmin, ct);
        var myProfile = viewerUserId is int v ? await players.FindProfileIdAsync(v, ct) : null;

        var teamRows = await db.TournamentTeams.AsNoTracking().Where(t => t.TournamentId == id)
            .OrderBy(t => t.Seed ?? int.MaxValue).ThenBy(t => t.Id)
            .Select(t => new
            {
                t.Id, t.TeamName, t.Status, t.Seed, t.FinalPlacement, t.Player1ProfileId, t.Player2ProfileId,
                P1 = new { Name = t.Player1.User.Name + " " + t.Player1.User.LastName, t.Player1.AvatarUrl, t.Player1.AvatarUpdatedAt, t.Player1.ProfileImage, t.Player1.RatingAverage },
                P2 = new { Name = t.Player2.User.Name + " " + t.Player2.User.LastName, t.Player2.AvatarUrl, t.Player2.AvatarUpdatedAt, t.Player2.ProfileImage, t.Player2.RatingAverage },
            }).ToListAsync(ct);

        var myTeam = myProfile is int me
            ? teamRows.FirstOrDefault(t => ActiveTeams.Contains(t.Status) && (t.Player1ProfileId == me || t.Player2ProfileId == me))
            : null;

        // پیش‌نویس فقط برای مدیر؛ لغوشده برای مدیر و شرکت‌کنندگان
        if (meta.Status == TournamentStatus.Draft && !canManage)
            return ServiceResult<TournamentDetailDto>.Fail(404, "TOURNAMENT_NOT_FOUND", "تورنمنت پیدا نشد");
        if (meta.Status == TournamentStatus.Cancelled && !canManage && myTeam is null)
            return ServiceResult<TournamentDetailDto>.Fail(404, "TOURNAMENT_NOT_FOUND", "تورنمنت پیدا نشد");

        // بقیه فقط تیم‌های تأییدشده و تیم خودشان را می‌بینند
        var visible = teamRows.Where(t => canManage || t.Status == TournamentTeamStatus.Registered
                                                       || (myTeam is not null && t.Id == myTeam.Id)).ToList();

        string NameOf(string? teamName, string p1, string p2) => string.IsNullOrWhiteSpace(teamName) ? $"{p1} / {p2}" : teamName;

        var teams = visible.Select(t => new TournamentTeamDto(t.Id, NameOf(t.TeamName, t.P1.Name, t.P2.Name), t.Status, t.Seed, t.FinalPlacement,
            new PlayerMiniDto(t.Player1ProfileId, t.P1.Name, CardQueryService.Avatar(t.P1.AvatarUrl, t.P1.AvatarUpdatedAt, t.P1.ProfileImage), t.P1.RatingAverage),
            new PlayerMiniDto(t.Player2ProfileId, t.P2.Name, CardQueryService.Avatar(t.P2.AvatarUrl, t.P2.AvatarUpdatedAt, t.P2.ProfileImage), t.P2.RatingAverage))).ToList();
        var names = teams.ToDictionary(t => t.Id, t => t.Name);

        var matchEntities = await db.TournamentMatches.AsNoTracking().Include(m => m.Court)
            .Where(m => m.TournamentId == id).OrderBy(m => m.Round).ThenBy(m => m.Position).ToListAsync(ct);

        string? TeamName(int? teamId) => teamId is int t && names.TryGetValue(t, out var n) ? n : null;
        var matches = matchEntities.Select(m => new TournamentMatchDto(m.Id, m.Round, m.Position, m.Team1Id, TeamName(m.Team1Id),
            m.Team2Id, TeamName(m.Team2Id), m.WinnerTeamId, m.Team1Sets, m.Team2Sets, TournamentScoring.ParseSets(m.SetScoresJson),
            m.Status, m.CourtId, m.Court?.Name, m.ScheduledStart, m.ScheduledEnd)).ToList();

        var standings = meta.Format == TournamentFormat.RoundRobin
            ? TournamentScoring.Standings(teams.Where(t => t.Status == TournamentTeamStatus.Registered).ToDictionary(t => t.Id, t => t.Name), matchEntities)
            : new List<StandingRowDto>();

        return ServiceResult<TournamentDetailDto>.Success(new TournamentDetailDto(card, meta.Description, meta.CancelReason,
            myTeam?.Id, canManage, teams, matches, standings));
    }
}
