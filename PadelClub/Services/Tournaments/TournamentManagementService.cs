using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// مدیریت تورنمنت توسط باشگاه: ساخت، باز و بستن ثبت‌نام، شروع (تولید جدول)، زمان‌بندی، نتیجه و پایان
public class TournamentManagementService(AppDbContext db, ClubAccessService access, TournamentFinanceService finance, TimeProvider time)
{
    private static readonly TournamentTeamStatus[] ActiveTeams =
        { TournamentTeamStatus.PendingPartner, TournamentTeamStatus.Registered };

    private static readonly CourtBookingStatus[] LiveBookings =
        { CourtBookingStatus.Confirmed, CourtBookingStatus.CheckedIn, CourtBookingStatus.Completed, CourtBookingStatus.NoShow };

    // =====================================================================
    // ساخت و ویرایش
    // =====================================================================
    public async Task<ServiceResult<int>> CreateAsync(int userId, bool isAdmin, TournamentUpsertDto dto, CancellationToken ct)
    {
        if (!await access.CanManageAsync(dto.ClubId, userId, isAdmin, ct))
            return ServiceResult<int>.Fail(403, "FORBIDDEN", "این باشگاه متعلق به شما نیست");
        if (!await db.Clubs.AnyAsync(c => c.Id == dto.ClubId && c.IsActive && c.Status == ClubStatus.Approved, ct))
            return ServiceResult<int>.Fail(409, "CLUB_NOT_APPROVED", "فقط باشگاه تأییدشده می‌تواند تورنمنت برگزار کند");

        var invalid = Validate(dto);
        if (invalid is not null) return ServiceResult<int>.Fail(invalid.Status, invalid.Code!, invalid.Message!);

        var t = new Tournament { ClubId = dto.ClubId, Status = TournamentStatus.Draft, CreatedAt = time.GetUtcNow().UtcDateTime };
        Apply(t, dto);
        db.Tournaments.Add(t);
        await db.SaveChangesAsync(ct);
        return ServiceResult<int>.Success(t.Id);
    }

    public async Task<ServiceResult<bool>> UpdateAsync(int id, int userId, bool isAdmin, TournamentUpsertDto dto, CancellationToken ct)
    {
        var load = await LoadAsync(id, userId, isAdmin, ct);
        if (!load.Ok) return load.ToFailure();
        var t = load.Value!;

        if (t.Status is not (TournamentStatus.Draft or TournamentStatus.RegistrationOpen))
            return ServiceResult.Fail(409, "TOURNAMENT_LOCKED", "این تورنمنت دیگر قابل ویرایش نیست");

        var invalid = Validate(dto);
        if (invalid is not null) return ServiceResult.Fail(invalid.Status, invalid.Code!, invalid.Message!);

        var teams = await db.TournamentTeams.CountAsync(x => x.TournamentId == id && ActiveTeams.Contains(x.Status), ct);
        if (teams > 0)
        {
            var rulesChanged = t.Format != dto.Format || t.EntryFee != dto.EntryFee || t.RequiredGender != dto.RequiredGender
                               || t.MinSkillLevel != dto.MinSkillLevel || t.MaxSkillLevel != dto.MaxSkillLevel;
            if (rulesChanged)
                return ServiceResult.Fail(409, "LOCKED_AFTER_REGISTRATION", "بعد از اولین ثبت‌نام، قالب، ورودیه و شرایط شرکت قابل تغییر نیست");
            if (dto.MaxTeams < teams)
                return ServiceResult.Fail(409, "CAPACITY_BELOW_TEAMS", "ظرفیت کمتر از تعداد تیم‌های ثبت‌نام‌شده است");
        }

        Apply(t, dto);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // =====================================================================
    // ثبت‌نام
    // =====================================================================
    public async Task<ServiceResult<bool>> OpenRegistrationAsync(int id, int userId, bool isAdmin, CancellationToken ct)
    {
        var load = await LoadAsync(id, userId, isAdmin, ct);
        if (!load.Ok) return load.ToFailure();
        var t = load.Value!;

        if (t.Status != TournamentStatus.Draft) return ServiceResult.Fail(409, "INVALID_STATE", "فقط پیش‌نویس قابل انتشار است");
        if (t.RegistrationDeadline <= time.GetUtcNow().UtcDateTime)
            return ServiceResult.Fail(400, "DEADLINE_PASSED", "مهلت ثبت‌نام باید در آینده باشد");

        t.Status = TournamentStatus.RegistrationOpen;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    public async Task<ServiceResult<bool>> CloseRegistrationAsync(int id, int userId, bool isAdmin, CancellationToken ct)
    {
        var load = await LoadAsync(id, userId, isAdmin, ct);
        if (!load.Ok) return load.ToFailure();
        var t = load.Value!;

        if (t.Status != TournamentStatus.RegistrationOpen) return ServiceResult.Fail(409, "INVALID_STATE", "ثبت‌نام باز نیست");
        await CloseInternalAsync(t, ct);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // کار زمان‌بندی‌شده: ثبت‌نام‌هایی که مهلتشان تمام شده بسته می‌شوند
    public async Task<int> CloseDueRegistrationsAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var due = await db.Tournaments.Where(t => t.IsActive && t.Status == TournamentStatus.RegistrationOpen && t.RegistrationDeadline <= now)
            .Take(100).ToListAsync(ct);
        foreach (var t in due) await CloseInternalAsync(t, ct);
        if (due.Count > 0) await db.SaveChangesAsync(ct);
        return due.Count;
    }

    // تیم‌هایی که هم‌تیمی‌شان جواب نداده حذف و ورودیه‌شان برگردانده می‌شود
    private async Task CloseInternalAsync(Tournament t, CancellationToken ct)
    {
        var pending = await db.TournamentTeams.Where(x => x.TournamentId == t.Id && x.Status == TournamentTeamStatus.PendingPartner).ToListAsync(ct);
        foreach (var team in pending)
        {
            team.Status = TournamentTeamStatus.Withdrawn;
            await finance.RefundAsync(team, 100m, ct);
        }
        t.Status = TournamentStatus.RegistrationClosed;
    }

    public async Task<ServiceResult<bool>> SetSeedsAsync(int id, int userId, bool isAdmin, SeedsUpdateDto dto, CancellationToken ct)
    {
        var load = await LoadAsync(id, userId, isAdmin, ct);
        if (!load.Ok) return load.ToFailure();
        if (load.Value!.Status is not (TournamentStatus.RegistrationOpen or TournamentStatus.RegistrationClosed))
            return ServiceResult.Fail(409, "INVALID_STATE", "Seed فقط پیش از شروع قابل تعیین است");

        if (dto.Seeds.Select(s => s.Seed).Distinct().Count() != dto.Seeds.Count || dto.Seeds.Select(s => s.TeamId).Distinct().Count() != dto.Seeds.Count)
            return ServiceResult.Fail(400, "DUPLICATE_SEED", "Seed یا تیم تکراری است");

        var teams = await db.TournamentTeams.Where(x => x.TournamentId == id && x.Status == TournamentTeamStatus.Registered).ToListAsync(ct);
        if (dto.Seeds.Any(s => teams.All(t => t.Id != s.TeamId)))
            return ServiceResult.Fail(400, "INVALID_TEAM", "تیم معتبر نیست");

        foreach (var team in teams) team.Seed = dto.Seeds.FirstOrDefault(s => s.TeamId == team.Id)?.Seed;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // =====================================================================
    // شروع و تولید جدول
    // =====================================================================
    public async Task<ServiceResult<bool>> StartAsync(int id, int userId, bool isAdmin, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var load = await LoadAsync(id, userId, isAdmin, ct);
            if (!load.Ok) return load.ToFailure();
            var t = load.Value!;

            if (t.Status != TournamentStatus.RegistrationClosed)
                return ServiceResult.Fail(409, "INVALID_STATE", "ابتدا ثبت‌نام را ببندید");

            var teams = await db.TournamentTeams.Where(x => x.TournamentId == id && x.Status == TournamentTeamStatus.Registered).ToListAsync(ct);
            if (teams.Count < Math.Max(2, t.MinTeams))
                return ServiceResult.Fail(409, "NOT_ENOUGH_TEAMS", "تعداد تیم‌ها به حداقل لازم نرسیده است");

            // تیم‌های دارای Seed اول، بقیه با قرعه‌ی قابل تکرار (بر اساس شناسه تورنمنت)
            var rng = new Random(id);
            var ordered = teams.Where(x => x.Seed != null).OrderBy(x => x.Seed).ThenBy(x => x.Id)
                .Concat(teams.Where(x => x.Seed == null).OrderBy(_ => rng.Next()).ThenBy(x => x.Id)).ToList();
            for (var i = 0; i < ordered.Count; i++) ordered[i].Seed = i + 1;
            var teamIds = ordered.Select(x => x.Id).ToList();

            if (t.Format == TournamentFormat.SingleElimination) await BuildEliminationAsync(t, teamIds, ct);
            else BuildRoundRobin(t, teamIds);

            t.Status = TournamentStatus.InProgress;
            await NotifyTeamsAsync(teams, "شروع تورنمنت", $"تورنمنت «{t.Title}» شروع شد. جدول بازی‌ها را ببینید", ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return ServiceResult.Done();
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult.Fail(409, "CONCURRENT_UPDATE", "تورنمنت هم‌زمان شروع شد؛ دوباره تلاش کنید");
        }
    }

    private async Task BuildEliminationAsync(Tournament t, List<int> teamIds, CancellationToken ct)
    {
        var slots = BracketGenerator.SingleElimination(teamIds);
        var matches = slots.Select(s => new TournamentMatch
        {
            TournamentId = t.Id, Round = s.Round, Position = s.Position, Team1Id = s.Team1Id, Team2Id = s.Team2Id,
            Status = s.IsBye ? TournamentMatchStatus.Bye : TournamentMatchStatus.Pending
        }).ToList();
        db.TournamentMatches.AddRange(matches);
        await db.SaveChangesAsync(ct);                       // شناسه‌ها برای اتصال دور بعد لازم است

        var byKey = matches.ToDictionary(m => (m.Round, m.Position));
        foreach (var slot in slots.Where(s => s.NextRound is not null))
        {
            var current = byKey[(slot.Round, slot.Position)];
            current.NextMatchId = byKey[(slot.NextRound!.Value, slot.NextPosition!.Value)].Id;
            current.NextMatchSlot = slot.NextSlot;
        }

        // برنده‌ی Bye مستقیم به دور بعد می‌رود
        foreach (var bye in matches.Where(m => m.Status == TournamentMatchStatus.Bye))
        {
            bye.WinnerTeamId = bye.Team1Id ?? bye.Team2Id;
            var next = byKey[(bye.Round + 1, bye.Position / 2)];
            if (bye.NextMatchSlot == 1) next.Team1Id = bye.WinnerTeamId; else next.Team2Id = bye.WinnerTeamId;
        }
    }

    private void BuildRoundRobin(Tournament t, List<int> teamIds)
    {
        foreach (var p in BracketGenerator.RoundRobin(teamIds))
            db.TournamentMatches.Add(new TournamentMatch
            {
                TournamentId = t.Id, Round = p.Round, Position = p.Position, Team1Id = p.Team1Id, Team2Id = p.Team2Id,
                Status = TournamentMatchStatus.Pending
            });
    }

    // =====================================================================
    // زمان‌بندی، نتیجه، پیروزی با انصراف حریف
    // =====================================================================
    public async Task<ServiceResult<bool>> ScheduleMatchAsync(int tournamentId, int matchId, int userId, bool isAdmin, ScheduleMatchDto dto, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var load = await LoadAsync(tournamentId, userId, isAdmin, ct);
        if (!load.Ok) return load.ToFailure();
        var t = load.Value!;
        if (t.Status != TournamentStatus.InProgress) return ServiceResult.Fail(409, "INVALID_STATE", "تورنمنت در حال برگزاری نیست");

        var m = await db.TournamentMatches.FirstOrDefaultAsync(x => x.Id == matchId && x.TournamentId == tournamentId, ct);
        if (m is null) return ServiceResult.Fail(404, "MATCH_NOT_FOUND", "بازی پیدا نشد");
        if (m.Team1Id is null || m.Team2Id is null) return ServiceResult.Fail(409, "TEAMS_NOT_READY", "تیم‌های این بازی هنوز مشخص نشده‌اند");
        if (m.Status is not (TournamentMatchStatus.Pending or TournamentMatchStatus.Scheduled))
            return ServiceResult.Fail(409, "ALREADY_FINISHED", "این بازی تمام شده است");

        var now = time.GetUtcNow().UtcDateTime;
        var start = SlotService.ToUtc(dto.StartTime);
        var end = SlotService.ToUtc(dto.EndTime);
        if (end <= start || start <= now) return ServiceResult.Fail(400, "INVALID_TIME", "زمان بازی معتبر نیست");

        if (!await db.Courts.AnyAsync(c => c.Id == dto.CourtId && c.ClubId == t.ClubId && c.IsActive, ct))
            return ServiceResult.Fail(400, "INVALID_COURT", "زمین باید متعلق به همین باشگاه باشد");

        // زمین در این بازه نباید رزرو، بلاک یا بازی دیگری داشته باشد
        var ownBlockId = m.CourtBlockId ?? 0;
        var busy = await db.CourtBookings.AnyAsync(b => b.CourtTimeSlot.CourtId == dto.CourtId
                && b.CourtTimeSlot.StartTime < end && b.CourtTimeSlot.EndTime > start
                && ((b.Status == CourtBookingStatus.PendingPayment && b.HoldExpiresAt > now) || LiveBookings.Contains(b.Status)), ct)
            || await db.CourtBlocks.AnyAsync(b => b.CourtId == dto.CourtId && b.StartTime < end && b.EndTime > start && b.Id != ownBlockId, ct)
            || await db.TournamentMatches.AnyAsync(x => x.Id != m.Id && x.CourtId == dto.CourtId
                && x.ScheduledStart < end && x.ScheduledEnd > start, ct);
        if (busy) return ServiceResult.Fail(409, "COURT_BUSY", "زمین در این بازه آزاد نیست");

        // ابتدا بلاک جدید ساخته و به بازی وصل می‌شود؛ حذف بلاک قبلی بعد از تعویض FK انجام می‌گیرد
        // تا محدودیت Restrict مانع ذخیره‌ی بلاک جدید نشود. کل عملیات در یک تراکنش است.
        var block = new CourtBlock
        {
            CourtId = dto.CourtId, StartTime = start, EndTime = end, Reason = BlockReason.Tournament,
            Note = $"{t.Title} - دور {m.Round}", CreatedByUserId = userId, CreatedAt = now
        };
        db.CourtBlocks.Add(block);
        await db.SaveChangesAsync(ct);

        var oldBlockId = m.CourtBlockId;
        m.CourtId = dto.CourtId;
        m.ScheduledStart = start;
        m.ScheduledEnd = end;
        m.CourtBlockId = block.Id;
        m.Status = TournamentMatchStatus.Scheduled;
        await db.SaveChangesAsync(ct);

        if (oldBlockId is int oldId)
        {
            var old = await db.CourtBlocks.FirstOrDefaultAsync(b => b.Id == oldId, ct);
            if (old is not null) db.CourtBlocks.Remove(old);
        }

        var teams = await db.TournamentTeams.Where(x => x.Id == m.Team1Id || x.Id == m.Team2Id).ToListAsync(ct);
        await NotifyTeamsAsync(teams, "زمان بازی مشخص شد", $"بازی شما در تورنمنت «{t.Title}» زمان‌بندی شد", ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ServiceResult.Done();
    }

    public async Task<ServiceResult<bool>> EnterResultAsync(int tournamentId, int matchId, int userId, bool isAdmin, MatchResultDto dto, CancellationToken ct)
    {
        var load = await LoadAsync(tournamentId, userId, isAdmin, ct);
        if (!load.Ok) return load.ToFailure();
        var t = load.Value!;

        var m = await LoadPlayableMatchAsync(t, matchId, ct);
        if (!m.Ok) return m.ToFailure();
        var match = m.Value!;

        var score = TournamentScoring.Evaluate(dto.Sets);
        if (!score.Ok) return ServiceResult.Fail(400, "INVALID_SCORE", score.Error!);

        match.Team1Sets = score.Team1Sets;
        match.Team2Sets = score.Team2Sets;
        match.SetScoresJson = TournamentScoring.Serialize(dto.Sets);
        match.WinnerTeamId = score.Team1Sets > score.Team2Sets ? match.Team1Id : match.Team2Id;
        match.Status = TournamentMatchStatus.Completed;

        await FinishMatchAsync(t, match, ct);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // یک تیم حاضر نشده؛ برنده ۲-۰ حساب می‌شود
    public async Task<ServiceResult<bool>> WalkoverAsync(int tournamentId, int matchId, int userId, bool isAdmin, WalkoverDto dto, CancellationToken ct)
    {
        var load = await LoadAsync(tournamentId, userId, isAdmin, ct);
        if (!load.Ok) return load.ToFailure();
        var t = load.Value!;

        var m = await LoadPlayableMatchAsync(t, matchId, ct);
        if (!m.Ok) return m.ToFailure();
        var match = m.Value!;

        if (dto.WinnerTeamId != match.Team1Id && dto.WinnerTeamId != match.Team2Id)
            return ServiceResult.Fail(400, "INVALID_WINNER", "برنده باید یکی از دو تیم این بازی باشد");

        match.WinnerTeamId = dto.WinnerTeamId;
        match.Team1Sets = dto.WinnerTeamId == match.Team1Id ? 2 : 0;
        match.Team2Sets = dto.WinnerTeamId == match.Team2Id ? 2 : 0;
        match.Status = TournamentMatchStatus.Walkover;

        await FinishMatchAsync(t, match, ct);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    private async Task<ServiceResult<TournamentMatch>> LoadPlayableMatchAsync(Tournament t, int matchId, CancellationToken ct)
    {
        if (t.Status != TournamentStatus.InProgress)
            return ServiceResult<TournamentMatch>.Fail(409, "INVALID_STATE", "تورنمنت در حال برگزاری نیست");

        var m = await db.TournamentMatches.FirstOrDefaultAsync(x => x.Id == matchId && x.TournamentId == t.Id, ct);
        if (m is null) return ServiceResult<TournamentMatch>.Fail(404, "MATCH_NOT_FOUND", "بازی پیدا نشد");
        if (m.Team1Id is null || m.Team2Id is null) return ServiceResult<TournamentMatch>.Fail(409, "TEAMS_NOT_READY", "تیم‌های این بازی هنوز مشخص نشده‌اند");
        if (m.Status is TournamentMatchStatus.Completed or TournamentMatchStatus.Walkover or TournamentMatchStatus.Bye)
            return ServiceResult<TournamentMatch>.Fail(409, "ALREADY_FINISHED", "نتیجه‌ی این بازی قبلاً ثبت شده است");
        return ServiceResult<TournamentMatch>.Success(m);
    }

    // برنده به دور بعد می‌رود؛ بازنده جایگاه نهایی می‌گیرد؛ اگر آخرین بازی بود تورنمنت تمام می‌شود
    private async Task FinishMatchAsync(Tournament t, TournamentMatch match, CancellationToken ct)
    {
        if (t.Format == TournamentFormat.SingleElimination)
        {
            var rounds = await db.TournamentMatches.Where(x => x.TournamentId == t.Id).MaxAsync(x => x.Round, ct);
            var loserId = match.WinnerTeamId == match.Team1Id ? match.Team2Id : match.Team1Id;

            // بازنده‌ی فینال ۲، نیمه‌نهایی ۳ (مشترک)، یک‌چهارم ۵ و ...
            var loser = await db.TournamentTeams.FirstAsync(x => x.Id == loserId, ct);
            loser.FinalPlacement = (1 << (rounds - match.Round)) + 1;

            if (match.NextMatchId is int nextId)
            {
                var next = await db.TournamentMatches.FirstAsync(x => x.Id == nextId, ct);
                if (match.NextMatchSlot == 1) next.Team1Id = match.WinnerTeamId; else next.Team2Id = match.WinnerTeamId;
            }
            else
            {
                var champion = await db.TournamentTeams.FirstAsync(x => x.Id == match.WinnerTeamId, ct);
                champion.FinalPlacement = 1;
                await CompleteAsync(t, ct);
            }
            return;
        }

        // لیگ: وقتی همه‌ی بازی‌ها تمام شد، جایگاه‌ها از روی رده‌بندی تعیین می‌شود
        await db.SaveChangesAsync(ct);
        var remaining = await db.TournamentMatches.AnyAsync(x => x.TournamentId == t.Id
            && (x.Status == TournamentMatchStatus.Pending || x.Status == TournamentMatchStatus.Scheduled), ct);
        if (remaining) return;

        var teams = await db.TournamentTeams.Where(x => x.TournamentId == t.Id && x.Status == TournamentTeamStatus.Registered).ToListAsync(ct);
        var matches = await db.TournamentMatches.Where(x => x.TournamentId == t.Id).ToListAsync(ct);
        var table = TournamentScoring.Standings(teams.ToDictionary(x => x.Id, x => x.Id.ToString()), matches);
        for (var i = 0; i < table.Count; i++) teams.First(x => x.Id == table[i].TeamId).FinalPlacement = i + 1;
        await CompleteAsync(t, ct);
    }

    private async Task CompleteAsync(Tournament t, CancellationToken ct)
    {
        t.Status = TournamentStatus.Completed;
        var teams = await db.TournamentTeams.Where(x => x.TournamentId == t.Id && x.Status == TournamentTeamStatus.Registered).ToListAsync(ct);
        await NotifyTeamsAsync(teams, "پایان تورنمنت", $"تورنمنت «{t.Title}» تمام شد. نتیجه‌ی نهایی را ببینید", ct);
    }

    // =====================================================================
    // لغو
    // =====================================================================
    public async Task<ServiceResult<bool>> CancelAsync(int id, int userId, bool isAdmin, TournamentCancelDto dto, CancellationToken ct)
    {
        var load = await LoadAsync(id, userId, isAdmin, ct);
        if (!load.Ok) return load.ToFailure();
        var t = load.Value!;

        if (t.Status is TournamentStatus.Completed or TournamentStatus.Cancelled)
            return ServiceResult.Fail(409, "INVALID_STATE", "این تورنمنت قابل لغو نیست");

        // ورودیه همه‌ی تیم‌ها ۱۰۰٪ برمی‌گردد
        var teams = await db.TournamentTeams.Where(x => x.TournamentId == id && ActiveTeams.Contains(x.Status)).ToListAsync(ct);
        foreach (var team in teams) await finance.RefundAsync(team, 100m, ct);

        // زمین‌هایی که برای بازی‌ها بلاک شده بودند آزاد می‌شوند
        var blockIds = await db.TournamentMatches.Where(x => x.TournamentId == id && x.CourtBlockId != null)
            .Select(x => x.CourtBlockId!.Value).ToListAsync(ct);
        var blocks = await db.CourtBlocks.Where(b => blockIds.Contains(b.Id)).ToListAsync(ct);
        db.CourtBlocks.RemoveRange(blocks);

        t.Status = TournamentStatus.Cancelled;
        t.CancelReason = dto.Reason;
        await NotifyTeamsAsync(teams, "لغو تورنمنت", $"تورنمنت «{t.Title}» لغو شد و ورودیه به کیف پول شما برگشت", ct);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // =====================================================================
    // کمکی‌ها
    // =====================================================================
    private async Task<ServiceResult<Tournament>> LoadAsync(int id, int userId, bool isAdmin, CancellationToken ct)
    {
        var t = await db.Tournaments.FirstOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
        if (t is null) return ServiceResult<Tournament>.Fail(404, "TOURNAMENT_NOT_FOUND", "تورنمنت پیدا نشد");
        if (!await access.CanManageAsync(t.ClubId, userId, isAdmin, ct))
            return ServiceResult<Tournament>.Fail(403, "FORBIDDEN", "این تورنمنت متعلق به باشگاه شما نیست");
        return ServiceResult<Tournament>.Success(t);
    }

    private ServiceResult<bool>? Validate(TournamentUpsertDto dto)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var start = SlotService.ToUtc(dto.StartDate);
        var end = SlotService.ToUtc(dto.EndDate);
        var deadline = SlotService.ToUtc(dto.RegistrationDeadline);

        if (dto.MinTeams > dto.MaxTeams) return ServiceResult.Fail(400, "INVALID_TEAMS", "حداقل تیم نمی‌تواند از حداکثر بیشتر باشد");
        if (start <= now) return ServiceResult.Fail(400, "INVALID_START", "تاریخ شروع باید در آینده باشد");
        if (end < start) return ServiceResult.Fail(400, "INVALID_END", "تاریخ پایان باید بعد از شروع باشد");
        if (deadline > start) return ServiceResult.Fail(400, "INVALID_DEADLINE", "مهلت ثبت‌نام باید پیش از شروع باشد");
        if (dto.MinSkillLevel is not null && dto.MaxSkillLevel is not null && dto.MinSkillLevel > dto.MaxSkillLevel)
            return ServiceResult.Fail(400, "INVALID_SKILL_RULE", "بازه سطح مهارت معتبر نیست");
        return null;
    }

    private static void Apply(Tournament t, TournamentUpsertDto dto)
    {
        t.Title = dto.Title.Trim();
        t.Description = dto.Description;
        t.BannerUrl = dto.BannerUrl;
        t.Format = dto.Format;
        t.StartDate = SlotService.ToUtc(dto.StartDate);
        t.EndDate = SlotService.ToUtc(dto.EndDate);
        t.RegistrationDeadline = SlotService.ToUtc(dto.RegistrationDeadline);
        t.MinTeams = dto.MinTeams;
        t.MaxTeams = dto.MaxTeams;
        t.EntryFee = dto.EntryFee;
        t.PrizeDescription = dto.PrizeDescription;
        t.RequiredGender = dto.RequiredGender;
        t.MinSkillLevel = dto.MinSkillLevel;
        t.MaxSkillLevel = dto.MaxSkillLevel;
    }

    private async Task NotifyTeamsAsync(IEnumerable<TournamentTeam> teams, string title, string body, CancellationToken ct)
    {
        var profileIds = teams.SelectMany(x => new[] { x.Player1ProfileId, x.Player2ProfileId }).Distinct().ToList();
        var userIds = await db.PlayerProfiles.Where(p => profileIds.Contains(p.Id)).Select(p => p.UserId).ToListAsync(ct);
        foreach (var uid in userIds) Notifier.Add(db, uid, NotificationType.Tournament, title, body);
    }
}
