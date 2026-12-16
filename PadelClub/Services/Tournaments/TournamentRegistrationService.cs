using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;

namespace PadelClub.Services;

// ثبت‌نام تیم دو نفره: ثبت‌نام‌کننده ورودیه را می‌پردازد و هم‌تیمی باید دعوت را بپذیرد
public class TournamentRegistrationService(AppDbContext db, TournamentFinanceService finance, TimeProvider time)
{
    private static readonly TournamentTeamStatus[] ActiveTeams =
        { TournamentTeamStatus.PendingPartner, TournamentTeamStatus.Registered };

    public async Task<ServiceResult<int>> RegisterAsync(int userId, int profileId, int tournamentId, TeamRegisterDto dto, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var partnerId = dto.PartnerPlayerProfileId;
        if (partnerId == profileId) return ServiceResult<int>.Fail(400, "SAME_PLAYER", "هم‌تیمی باید بازیکن دیگری باشد");

        // شمارش ظرفیت و ثبت تیم در یک تراکنش تا دو ثبت‌نام همزمان از ظرفیت رد نشوند
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var t = await db.Tournaments.FirstOrDefaultAsync(x => x.Id == tournamentId && x.IsActive, ct);
        if (t is null) return ServiceResult<int>.Fail(404, "TOURNAMENT_NOT_FOUND", "تورنمنت پیدا نشد");
        if (t.Status != TournamentStatus.RegistrationOpen || t.RegistrationDeadline <= now)
            return ServiceResult<int>.Fail(409, "REGISTRATION_CLOSED", "ثبت‌نام این تورنمنت باز نیست");

        var ids = new[] { profileId, partnerId };
        var infos = await db.PlayerProfiles.AsNoTracking().Where(p => ids.Contains(p.Id) && p.IsActive)
            .Select(p => new { p.Id, p.UserId, p.SkillLevel, Gender = p.User.Gender }).ToListAsync(ct);
        if (infos.Count != 2) return ServiceResult<int>.Fail(404, "PARTNER_NOT_FOUND", "هم‌تیمی پیدا نشد");

        foreach (var info in infos)
        {
            var rule = CheckEligibility(t, info.Gender, info.SkillLevel);
            if (rule is not null) return ServiceResult<int>.Fail(403, rule.Value.Code, rule.Value.Message);
        }

        var blocked = await db.PlayerBlocks.AnyAsync(b =>
            (b.BlockerProfileId == profileId && b.BlockedProfileId == partnerId) ||
            (b.BlockerProfileId == partnerId && b.BlockedProfileId == profileId), ct);
        if (blocked) return ServiceResult<int>.Fail(403, "BLOCKED", "ثبت تیم با این بازیکن ممکن نیست");

        var alreadyIn = await db.TournamentTeams.AnyAsync(x => x.TournamentId == tournamentId && ActiveTeams.Contains(x.Status)
            && (ids.Contains(x.Player1ProfileId) || ids.Contains(x.Player2ProfileId)), ct);
        if (alreadyIn) return ServiceResult<int>.Fail(409, "ALREADY_REGISTERED", "یکی از بازیکنان قبلاً در این تورنمنت ثبت‌نام کرده است");

        var taken = await db.TournamentTeams.CountAsync(x => x.TournamentId == tournamentId && ActiveTeams.Contains(x.Status), ct);
        if (taken >= t.MaxTeams) return ServiceResult<int>.Fail(409, "TOURNAMENT_FULL", "ظرفیت تورنمنت تکمیل شده است");

        var team = new TournamentTeam
        {
            TournamentId = tournamentId, Player1ProfileId = profileId, Player2ProfileId = partnerId,
            TeamName = string.IsNullOrWhiteSpace(dto.TeamName) ? null : dto.TeamName.Trim(),
            Status = TournamentTeamStatus.PendingPartner, CreatedAt = now
        };
        db.TournamentTeams.Add(team);
        await db.SaveChangesAsync(ct);                       // شناسه تیم برای کلید یکتای ورودیه لازم است

        if (!await finance.ChargeEntryAsync(team, userId, t.EntryFee, ct))
            return ServiceResult<int>.Fail(402, "INSUFFICIENT_BALANCE", "موجودی کیف پول برای پرداخت ورودیه کافی نیست");   // بدون Commit: همه چیز برمی‌گردد

        var partnerUserId = infos.First(i => i.Id == partnerId).UserId;
        Notifier.Add(db, partnerUserId, NotificationType.Tournament, "دعوت به تورنمنت",
            $"شما برای تورنمنت «{t.Title}» به یک تیم دعوت شده‌اید", JsonSerializer.Serialize(new { tournamentId, teamId = team.Id }));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ServiceResult<int>.Success(team.Id);
    }

    // هم‌تیمی دعوت را می‌پذیرد یا رد می‌کند؛ با رد، ورودیه کامل برمی‌گردد
    public async Task<ServiceResult<bool>> RespondAsync(int profileId, int tournamentId, int teamId, bool accept, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var snapshot = await db.TournamentTeams.AsNoTracking().Include(x => x.Tournament)
            .FirstOrDefaultAsync(x => x.Id == teamId && x.TournamentId == tournamentId, ct);
        if (snapshot is null) return ServiceResult.Fail(404, "TEAM_NOT_FOUND", "تیم پیدا نشد");
        if (snapshot.Player2ProfileId != profileId) return ServiceResult.Fail(403, "FORBIDDEN", "این دعوت برای شما نیست");
        if (snapshot.Status != TournamentTeamStatus.PendingPartner) return ServiceResult.Fail(409, "INVALID_STATE", "این دعوت در انتظار پاسخ نیست");

        var t = snapshot.Tournament;
        var open = t.Status == TournamentStatus.RegistrationOpen && t.RegistrationDeadline > now;
        var shouldRegister = accept && open;
        var newStatus = shouldRegister ? TournamentTeamStatus.Registered : TournamentTeamStatus.Rejected;

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        // تغییر وضعیت به‌صورت شرطی: فقط یک درخواست می‌تواند از PendingPartner عبور کند
        var claimed = await db.TournamentTeams
            .Where(x => x.Id == teamId && x.TournamentId == tournamentId && x.Player2ProfileId == profileId
                        && x.Status == TournamentTeamStatus.PendingPartner)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, newStatus)
                .SetProperty(x => x.PartnerRespondedAt, now), ct);
        if (claimed == 0)
            return ServiceResult.Fail(409, "INVALID_STATE", "وضعیت این دعوت تغییر کرده است");

        var registrantUserId = await db.PlayerProfiles.Where(p => p.Id == snapshot.Player1ProfileId).Select(p => p.UserId).FirstAsync(ct);

        if (shouldRegister)
        {
            Notifier.Add(db, registrantUserId, NotificationType.Tournament, "تیم کامل شد", $"هم‌تیمی شما دعوت تورنمنت «{t.Title}» را پذیرفت");
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return ServiceResult.Done();
        }

        // رد یا پذیرفتن بعد از بسته‌شدن ثبت‌نام
        var team = await db.TournamentTeams.FirstAsync(x => x.Id == teamId, ct);
        team.Status = newStatus;
        team.PartnerRespondedAt = now;
        await finance.RefundAsync(team, 100m, ct);
        Notifier.Add(db, registrantUserId, NotificationType.Tournament, "دعوت رد شد", $"دعوت شما برای تورنمنت «{t.Title}» تکمیل نشد و ورودیه برگشت");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return accept ? ServiceResult.Fail(409, "REGISTRATION_CLOSED", "ثبت‌نام این تورنمنت بسته شده است") : ServiceResult.Done();
    }

    // انصراف هر یک از دو بازیکن؛ تا مهلت ثبت‌نام ۱۰۰٪ برمی‌گردد و بعد از آن بازپرداخت ندارد
    public async Task<ServiceResult<bool>> WithdrawAsync(int profileId, int tournamentId, int teamId, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var snapshot = await db.TournamentTeams.AsNoTracking().Include(x => x.Tournament)
            .FirstOrDefaultAsync(x => x.Id == teamId && x.TournamentId == tournamentId, ct);
        if (snapshot is null || (snapshot.Player1ProfileId != profileId && snapshot.Player2ProfileId != profileId))
            return ServiceResult.Fail(404, "TEAM_NOT_FOUND", "تیم پیدا نشد");
        if (!ActiveTeams.Contains(snapshot.Status)) return ServiceResult.Fail(409, "INVALID_STATE", "این تیم فعال نیست");

        var t = snapshot.Tournament;
        if (t.Status is not (TournamentStatus.RegistrationOpen or TournamentStatus.RegistrationClosed))
            return ServiceResult.Fail(409, "TOURNAMENT_STARTED", "بعد از شروع تورنمنت انصراف ممکن نیست");

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var claimed = await db.TournamentTeams
            .Where(x => x.Id == teamId && x.TournamentId == tournamentId
                        && ActiveTeams.Contains(x.Status)
                        && (x.Player1ProfileId == profileId || x.Player2ProfileId == profileId))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, TournamentTeamStatus.Withdrawn), ct);
        if (claimed == 0)
            return ServiceResult.Fail(409, "INVALID_STATE", "وضعیت این تیم تغییر کرده است");

        var team = await db.TournamentTeams.FirstAsync(x => x.Id == teamId, ct);
        team.Status = TournamentTeamStatus.Withdrawn;
        await finance.RefundAsync(team, now < t.RegistrationDeadline ? 100m : 0m, ct);

        var otherId = snapshot.Player1ProfileId == profileId ? snapshot.Player2ProfileId : snapshot.Player1ProfileId;
        var otherUserId = await db.PlayerProfiles.Where(p => p.Id == otherId).Select(p => p.UserId).FirstAsync(ct);
        Notifier.Add(db, otherUserId, NotificationType.Tournament, "انصراف از تورنمنت", $"تیم شما از تورنمنت «{t.Title}» انصراف داد");

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ServiceResult.Done();
    }

    // شرایط جنسیت و سطح مهارت تورنمنت
    private static (string Code, string Message)? CheckEligibility(Tournament t, GenderEnum gender, PlayerSkillLevel? skill)
    {
        if (t.RequiredGender is not null && t.RequiredGender != gender)
            return ("RULE_GENDER", "جنسیت یکی از بازیکنان با شرایط تورنمنت نمی‌خواند");

        if (t.MinSkillLevel is not null || t.MaxSkillLevel is not null)
        {
            if (skill is null) return ("SKILL_LEVEL_REQUIRED", "سطح بازی هر دو بازیکن باید در پروفایل ثبت شده باشد");
            if ((t.MinSkillLevel is not null && skill < t.MinSkillLevel) || (t.MaxSkillLevel is not null && skill > t.MaxSkillLevel))
                return ("RULE_SKILL", "سطح یکی از بازیکنان با شرایط تورنمنت نمی‌خواند");
        }
        return null;
    }
}
