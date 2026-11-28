using PadelClub.Api;
using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Entities.Macth;
using PadelClub.Enums;
using PadelPlatform.Domain.Enums;
using PadelClub.Entities.Macth;

namespace PadelClub.Controllers;

public sealed class MatchRuleDto
{
    public int? MinAge { get; set; }
    public int? MaxAge { get; set; }
    public GenderEnum? RequiredGender { get; set; }
    public PlayerSkillLevel? MinSkillLevel { get; set; }
    public PlayerSkillLevel? MaxSkillLevel { get; set; }
    [MaxLength(1000)] public string? Description { get; set; }
}

public sealed class MatchUpsertDto
{
    [Required, MaxLength(200)] public string Title { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }

    public MatchVisibility Visibility { get; set; } = MatchVisibility.Public;
    public MatchJoinMode JoinMode { get; set; } = MatchJoinMode.Automatic;
    public MatchUnfilledPolicy UnfilledPolicy { get; set; } = MatchUnfilledPolicy.Cancel;
    public MatchCostSplitType CostSplitType { get; set; } = MatchCostSplitType.Equal;

    [Range(0, 1_000_000_000)] public decimal TotalCost { get; set; }

    // تعداد بازیکنی که سازنده هنوز لازم دارد
    [Range(1, 3)] public int RequiredPlayersCount { get; set; } = 3;
    [Range(2, 4)] public int MinPlayers { get; set; } = 2;
    [Range(2, 4)] public int MaxPlayers { get; set; } = 4;

    public DateTime? RegistrationDeadline { get; set; }
    public DateTime? PaymentDeadline { get; set; }
    public DateTime? PreferredStartAt { get; set; }
    public DateTime? PreferredEndAt { get; set; }

    public int? CityId { get; set; }
    public int? ClubId { get; set; }

    public MatchRuleDto? Rule { get; set; }
}

public sealed class MatchSearchQuery
{
    public int? CityId { get; set; }
    public int? ClubId { get; set; }
    public PlayerSkillLevel? SkillLevel { get; set; }
    public GenderEnum? Gender { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public bool OnlyWithFreeSpots { get; set; } = true;
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class InviteCreateDto
{
    // خالی = لینک عمومی؛ پر = دعوت مستقیم یک دوست
    public int? InvitedPlayerProfileId { get; set; }
    public DateTime? ExpiresAt { get; set; }
    [Range(1, 100)] public int? MaxUses { get; set; }
}

public sealed class InviteJoinDto
{
    [Required] public string Token { get; set; } = null!;
}

public sealed class ParticipantRespondDto
{
    public bool Accept { get; set; }
    [MaxLength(1000)] public string? Reason { get; set; }
}

public record MatchListItemDto(int Id, string Title, int? CityId, int? ClubId, DateTime? PreferredStartAt,
    DateTime? PreferredEndAt, int Capacity, int AcceptedCount, decimal TotalCost, MatchCostSplitType CostSplitType,
    MatchJoinMode JoinMode, string CreatorName, PlayerSkillLevel? MinSkillLevel, PlayerSkillLevel? MaxSkillLevel,
    GenderEnum? RequiredGender);

public record MatchParticipantDto(int Id, int PlayerProfileId, string Name, string? AvatarUrl,
    MatchParticipantStatus Status, DateTime JoinedAt);

public record MatchDetailDto(int Id, string Title, string? Description, MatchVisibility Visibility,
    MatchJoinMode JoinMode, MatchUnfilledPolicy UnfilledPolicy, MatchCostSplitType CostSplitType, decimal TotalCost,
    int RequiredPlayersCount, int MinPlayers, int MaxPlayers, int Capacity, MatchStatus Status,
    DateTime? RegistrationDeadline, DateTime? PaymentDeadline, DateTime? PreferredStartAt, DateTime? PreferredEndAt,
    int? CityId, int? ClubId, int CreatorPlayerProfileId, MatchRuleDto? Rule, List<MatchParticipantDto> Participants);

[Route("api/matches")]
public class MatchesController : ApiControllerBase
{
    public MatchesController(AppDbContext db) : base(db) { }

    private static readonly MatchParticipantStatus[] Active =
        { MatchParticipantStatus.Pending, MatchParticipantStatus.Accepted, MatchParticipantStatus.Waitlisted };

    // ظرفیت پذیرش = سازنده + بازیکنان موردنیاز، حداکثر MaxPlayers
    private static int Capacity(Match m) => m.MaxPlayers < 1 + m.RequiredPlayersCount ? m.MaxPlayers : 1 + m.RequiredPlayersCount;

    // ---------- بازی‌های باز (فقط عمومی‌ها) ----------
    [HttpGet]
    public async Task<ActionResult<PagedResult<MatchListItemDto>>> Search([FromQuery] MatchSearchQuery q, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var (page, size) = Paging.Normalize(q.Page, q.PageSize);
        var now = DateTime.UtcNow;

        var query = Db.Matches.AsNoTracking().Where(m => m.IsActive && m.Visibility == MatchVisibility.Public
            && m.Status == MatchStatus.Recruiting && (m.PreferredStartAt == null || m.PreferredStartAt > now)
            && m.CreatorPlayerProfileId != me
            // بازی کسی که او را بلاک کرده‌ام یا من را بلاک کرده نمایش داده نشود
            && !Db.PlayerBlocks.Any(b => (b.BlockerProfileId == me && b.BlockedProfileId == m.CreatorPlayerProfileId)
                                      || (b.BlockerProfileId == m.CreatorPlayerProfileId && b.BlockedProfileId == me))
            && !m.Participants.Any(p => p.PlayerProfileId == me && Active.Contains(p.Status)));

        if (q.CityId is int cityId) query = query.Where(m => m.CityId == cityId);
        if (q.ClubId is int clubId) query = query.Where(m => m.ClubId == clubId);
        if (q.From is DateTime from) query = query.Where(m => m.PreferredStartAt >= from);
        if (q.To is DateTime to) query = query.Where(m => m.PreferredStartAt <= to);
        if (q.SkillLevel is PlayerSkillLevel skill)
            query = query.Where(m => m.Rule == null
                || ((m.Rule.MinSkillLevel == null || m.Rule.MinSkillLevel <= skill)
                 && (m.Rule.MaxSkillLevel == null || m.Rule.MaxSkillLevel >= skill)));
        if (q.Gender is GenderEnum gender)
            query = query.Where(m => m.Rule == null || m.Rule.RequiredGender == null || m.Rule.RequiredGender == gender);
        if (q.OnlyWithFreeSpots)
            query = query.Where(m => m.Participants.Count(p => p.Status == MatchParticipantStatus.Accepted)
                < (m.MaxPlayers < 1 + m.RequiredPlayersCount ? m.MaxPlayers : 1 + m.RequiredPlayersCount));

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(m => m.PreferredStartAt).ThenByDescending(m => m.Id)
            .Skip((page - 1) * size).Take(size)
            .Select(m => new MatchListItemDto(m.Id, m.Title, m.CityId, m.ClubId, m.PreferredStartAt, m.PreferredEndAt,
                m.MaxPlayers < 1 + m.RequiredPlayersCount ? m.MaxPlayers : 1 + m.RequiredPlayersCount,
                m.Participants.Count(p => p.Status == MatchParticipantStatus.Accepted),
                m.TotalCost, m.CostSplitType, m.JoinMode,
                m.CreatorPlayerProfile.User.Name + " " + m.CreatorPlayerProfile.User.LastName,
                m.Rule == null ? null : m.Rule.MinSkillLevel,
                m.Rule == null ? null : m.Rule.MaxSkillLevel,
                m.Rule == null ? null : m.Rule.RequiredGender))
            .ToListAsync(ct);

        return new PagedResult<MatchListItemDto>(items, total, page, size);
    }

    // ---------- بازی‌های من ----------
    [HttpGet("mine")]
    public async Task<List<MatchListItemDto>> Mine(CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        return await Db.Matches.AsNoTracking()
            .Where(m => m.IsActive && m.Participants.Any(p => p.PlayerProfileId == me && Active.Contains(p.Status)))
            .OrderByDescending(m => m.Id)
            .Select(m => new MatchListItemDto(m.Id, m.Title, m.CityId, m.ClubId, m.PreferredStartAt, m.PreferredEndAt,
                m.MaxPlayers < 1 + m.RequiredPlayersCount ? m.MaxPlayers : 1 + m.RequiredPlayersCount,
                m.Participants.Count(p => p.Status == MatchParticipantStatus.Accepted),
                m.TotalCost, m.CostSplitType, m.JoinMode,
                m.CreatorPlayerProfile.User.Name + " " + m.CreatorPlayerProfile.User.LastName,
                m.Rule == null ? null : m.Rule.MinSkillLevel,
                m.Rule == null ? null : m.Rule.MaxSkillLevel,
                m.Rule == null ? null : m.Rule.RequiredGender))
            .ToListAsync(ct);
    }

    // ---------- جزئیات ----------
    [HttpGet("{id:int}")]
    public async Task<ActionResult<MatchDetailDto>> Get(int id, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var meta = await Db.Matches.AsNoTracking().Where(m => m.Id == id && m.IsActive)
            .Select(m => new
            {
                m.Visibility, m.CreatorPlayerProfileId,
                IsParticipant = m.Participants.Any(p => p.PlayerProfileId == me)
            }).FirstOrDefaultAsync(ct);
        if (meta is null) return NotFound();

        var isCreator = meta.CreatorPlayerProfileId == me;
        if (meta.Visibility == MatchVisibility.Private && !isCreator && !meta.IsParticipant && !IsAdmin)
            return NotFound();

        var dto = await Db.Matches.AsNoTracking().Where(m => m.Id == id)
            .Select(m => new MatchDetailDto(m.Id, m.Title, m.Description, m.Visibility, m.JoinMode, m.UnfilledPolicy,
                m.CostSplitType, m.TotalCost, m.RequiredPlayersCount, m.MinPlayers, m.MaxPlayers,
                m.MaxPlayers < 1 + m.RequiredPlayersCount ? m.MaxPlayers : 1 + m.RequiredPlayersCount, m.Status,
                m.RegistrationDeadline, m.PaymentDeadline, m.PreferredStartAt, m.PreferredEndAt, m.CityId, m.ClubId,
                m.CreatorPlayerProfileId,
                m.Rule == null ? null : new MatchRuleDto
                {
                    MinAge = m.Rule.MinAge, MaxAge = m.Rule.MaxAge, RequiredGender = m.Rule.RequiredGender,
                    MinSkillLevel = m.Rule.MinSkillLevel, MaxSkillLevel = m.Rule.MaxSkillLevel,
                    Description = m.Rule.Description
                },
                // سازنده همه را می‌بیند؛ بقیه فقط تأییدشده‌ها و خودشان را
                m.Participants.Where(p => p.Status == MatchParticipantStatus.Accepted
                        || p.PlayerProfileId == me || m.CreatorPlayerProfileId == me)
                    .OrderBy(p => p.JoinedAt)
                    .Select(p => new MatchParticipantDto(p.Id, p.PlayerProfileId,
                        p.PlayerProfile.User.Name + " " + p.PlayerProfile.User.LastName,
                        p.PlayerProfile.AvatarUrl, p.Status, p.JoinedAt)).ToList()))
            .FirstAsync(ct);
        return dto;
    }

    // ---------- ساخت ----------
    [HttpPost]
    public async Task<ActionResult<MatchDetailDto>> Create(MatchUpsertDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var invalid = await ValidateAsync(dto, null, ct);
        if (invalid is not null) return invalid;

        var now = DateTime.UtcNow;
        var match = new Match { CreatorPlayerProfileId = me, Status = MatchStatus.Recruiting };
        Apply(match, dto);
        match.Participants.Add(new MatchParticipant
        {
            PlayerProfileId = me, Status = MatchParticipantStatus.Accepted, JoinSource = MatchJoinSource.Creator,
            JoinedAt = now, AcceptedAt = now
        });
        Db.Matches.Add(match);
        await Db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(Get), new { id = match.Id }, (await Get(match.Id, ct)).Value);
    }

    // ---------- ویرایش (فقط سازنده) ----------
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, MatchUpsertDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var match = await Db.Matches.Include(m => m.Participants).Include(m => m.Rule)
            .FirstOrDefaultAsync(m => m.Id == id && m.IsActive, ct);
        if (match is null) return NotFound();
        if (match.CreatorPlayerProfileId != me) return Error(403, "FORBIDDEN", "فقط سازنده می‌تواند بازی را ویرایش کند");
        if (match.Status is not (MatchStatus.Draft or MatchStatus.Recruiting or MatchStatus.Full))
            return Error(409, "MATCH_LOCKED", "این بازی دیگر قابل ویرایش نیست");

        var accepted = match.Participants.Count(p => p.Status == MatchParticipantStatus.Accepted);
        var invalid = await ValidateAsync(dto, accepted, ct);
        if (invalid is not null) return invalid;

        Apply(match, dto);
        SyncFullStatus(match, accepted);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- لغو (فقط سازنده) ----------
    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var match = await Db.Matches.Include(m => m.CourtBooking).FirstOrDefaultAsync(m => m.Id == id && m.IsActive, ct);
        if (match is null) return NotFound();
        if (match.CreatorPlayerProfileId != me) return Error(403, "FORBIDDEN", "فقط سازنده می‌تواند بازی را لغو کند");
        if (match.Status is MatchStatus.InProgress or MatchStatus.Completed or MatchStatus.Cancelled or MatchStatus.Expired)
            return Error(409, "INVALID_STATE_TRANSITION", "این بازی قابل لغو نیست");

        // بازی با زمین رزروشده باید از مسیر لغو رزرو (سیاست لغو و بازپرداخت) لغو شود
        if (match.CourtBooking is not null)
            return Error(409, "BOOKING_ATTACHED", "ابتدا رزرو زمین را لغو کنید");

        match.Status = MatchStatus.Cancelled;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- پیوستن از جستجوی عمومی ----------
    [HttpPost("{id:int}/join")]
    public async Task<IActionResult> Join(int id, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var match = await LoadForUpdateAsync(id, ct);
        if (match is null) return NotFound();

        var (participant, error) = await JoinCoreAsync(match, me, MatchJoinSource.PublicSearch, false, ct);
        if (error is not null) return error;

        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new { status = participant!.Status });
    }

    // ---------- ترک بازی ----------
    [HttpPost("{id:int}/leave")]
    public async Task<IActionResult> Leave(int id, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var match = await LoadForUpdateAsync(id, ct);
        if (match is null) return NotFound();
        if (match.CreatorPlayerProfileId == me)
            return Error(400, "CREATOR_CANNOT_LEAVE", "سازنده باید بازی را لغو کند");
        if (match.Status is MatchStatus.InProgress or MatchStatus.Completed or MatchStatus.Cancelled or MatchStatus.Expired)
            return Error(409, "MATCH_LOCKED", "ترک این بازی ممکن نیست");

        var p = match.Participants.FirstOrDefault(x => x.PlayerProfileId == me && Active.Contains(x.Status));
        if (p is null) return Error(404, "NOT_PARTICIPANT", "شما در این بازی نیستید");

        var wasAccepted = p.Status == MatchParticipantStatus.Accepted;
        p.Status = MatchParticipantStatus.Left;
        p.LeftAt = DateTime.UtcNow;

        if (wasAccepted) PromoteWaitlist(match);
        SyncFullStatus(match, match.Participants.Count(x => x.Status == MatchParticipantStatus.Accepted));

        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    // ---------- پذیرش یا رد درخواست (فقط سازنده، برای JoinMode = ApprovalRequired) ----------
    [HttpPost("{id:int}/participants/{participantId:int}/respond")]
    public async Task<IActionResult> Respond(int id, int participantId, ParticipantRespondDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var match = await LoadForUpdateAsync(id, ct);
        if (match is null) return NotFound();
        if (match.CreatorPlayerProfileId != me) return Error(403, "FORBIDDEN", "فقط سازنده می‌تواند پاسخ دهد");

        var p = match.Participants.FirstOrDefault(x => x.Id == participantId);
        if (p is null) return NotFound();
        if (p.Status != MatchParticipantStatus.Pending)
            return Error(409, "INVALID_STATE_TRANSITION", "این درخواست در انتظار تأیید نیست");

        var now = DateTime.UtcNow;
        if (!dto.Accept)
        {
            p.Status = MatchParticipantStatus.Rejected;
            p.RejectionReason = dto.Reason;
        }
        else
        {
            var accepted = match.Participants.Count(x => x.Status == MatchParticipantStatus.Accepted);
            if (accepted >= Capacity(match)) p.Status = MatchParticipantStatus.Waitlisted;
            else { p.Status = MatchParticipantStatus.Accepted; p.AcceptedAt = now; }
            SyncFullStatus(match, match.Participants.Count(x => x.Status == MatchParticipantStatus.Accepted));
        }

        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    // ---------- لینک دعوت یا دعوت مستقیم دوست ----------
    [HttpPost("{id:int}/invites")]
    public async Task<IActionResult> CreateInvite(int id, InviteCreateDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var match = await Db.Matches.AsNoTracking().Where(m => m.Id == id && m.IsActive)
            .Select(m => new { m.CreatorPlayerProfileId, m.Status }).FirstOrDefaultAsync(ct);
        if (match is null) return NotFound();
        if (match.CreatorPlayerProfileId != me) return Error(403, "FORBIDDEN", "فقط سازنده می‌تواند دعوت بفرستد");
        if (match.Status is not (MatchStatus.Recruiting or MatchStatus.Full or MatchStatus.Draft))
            return Error(409, "MATCH_LOCKED", "برای این بازی دعوت جدید ممکن نیست");

        if (dto.ExpiresAt is not null && dto.ExpiresAt <= DateTime.UtcNow)
            return Error(400, "INVALID_EXPIRY", "تاریخ انقضا باید در آینده باشد");

        int? maxUses = dto.MaxUses;
        if (dto.InvitedPlayerProfileId is int friendId)
        {
            // فقط دوستِ تأییدشده قابل دعوت مستقیم است
            var (p1, p2) = me < friendId ? (me, friendId) : (friendId, me);
            var isFriend = await Db.PlayerFriendships.AnyAsync(f => f.Player1ProfileId == p1
                && f.Player2ProfileId == p2 && f.Status == FriendshipStatus.Accepted, ct);
            if (!isFriend) return Error(400, "NOT_A_FRIEND", "این بازیکن در لیست دوستان شما نیست");
            maxUses = 1;
        }

        // توکن خام فقط یک‌بار به سازنده برگردانده می‌شود؛ در دیتابیس فقط هش ذخیره می‌شود
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var invite = new MatchInvite
        {
            MatchId = id, TokenHash = Hash(token), CreatedByPlayerProfileId = me,
            InvitedPlayerProfileId = dto.InvitedPlayerProfileId, Status = MatchInviteStatus.Active,
            ExpiresAt = dto.ExpiresAt, MaxUses = maxUses, CreatedAt = DateTime.UtcNow
        };
        Db.MatchInvites.Add(invite);
        await Db.SaveChangesAsync(ct);

        return Ok(new { inviteId = invite.Id, token });
    }

    [HttpDelete("{id:int}/invites/{inviteId:int}")]
    public async Task<IActionResult> RevokeInvite(int id, int inviteId, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var invite = await Db.MatchInvites.FirstOrDefaultAsync(i => i.Id == inviteId && i.MatchId == id
            && i.CreatedByPlayerProfileId == me, ct);
        if (invite is null) return NotFound();
        if (invite.Status != MatchInviteStatus.Active)
            return Error(409, "INVALID_STATE_TRANSITION", "این دعوت فعال نیست");

        invite.Status = MatchInviteStatus.Revoked;
        invite.RevokedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- پیوستن با لینک دعوت (بازی خصوصی هم می‌شود) ----------
    [HttpPost("invites/join")]
    public async Task<IActionResult> JoinByInvite(InviteJoinDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var hash = Hash(dto.Token);
        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var invite = await Db.MatchInvites.FirstOrDefaultAsync(i => i.TokenHash == hash, ct);
        if (invite is null) return Error(404, "INVITE_NOT_FOUND", "لینک دعوت معتبر نیست");

        var now = DateTime.UtcNow;
        if (invite.Status != MatchInviteStatus.Active)
            return Error(409, "INVITE_INACTIVE", "این دعوت دیگر فعال نیست");
        if (invite.ExpiresAt is not null && invite.ExpiresAt <= now)
        {
            invite.Status = MatchInviteStatus.Expired;
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Error(409, "INVITE_EXPIRED", "این دعوت منقضی شده است");
        }
        if (invite.MaxUses is not null && invite.UsedCount >= invite.MaxUses)
            return Error(409, "INVITE_EXHAUSTED", "ظرفیت استفاده از این دعوت تمام شده است");
        if (invite.InvitedPlayerProfileId is not null && invite.InvitedPlayerProfileId != me)
            return Error(403, "INVITE_NOT_FOR_YOU", "این دعوت برای شما نیست");

        var match = await LoadForUpdateAsync(invite.MatchId, ct);
        if (match is null) return NotFound();

        // دعوت‌شده توسط سازنده بدون تأیید دوباره و بدون چک قوانین وارد می‌شود
        var (participant, error) = await JoinCoreAsync(match, me, MatchJoinSource.InviteLink, true, ct);
        if (error is not null) return error;

        invite.UsedCount++;
        if (invite.MaxUses is not null && invite.UsedCount >= invite.MaxUses) invite.Status = MatchInviteStatus.Expired;

        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new { matchId = match.Id, status = participant!.Status });
    }

    // =====================================================================
    // منطق مشترک
    // =====================================================================
    private Task<Match?> LoadForUpdateAsync(int id, CancellationToken ct)
        => Db.Matches.Include(m => m.Participants).Include(m => m.Rule)
            .FirstOrDefaultAsync(m => m.Id == id && m.IsActive, ct);

    private async Task<(MatchParticipant? participant, ObjectResult? error)> JoinCoreAsync(
        Match match, int profileId, MatchJoinSource source, bool skipRulesAndApproval, CancellationToken ct)
    {
        if (match.Status is not (MatchStatus.Recruiting or MatchStatus.Full))
            return (null, Error(409, "MATCH_NOT_OPEN", "ثبت‌نام در این بازی باز نیست"));
        if (source == MatchJoinSource.PublicSearch && match.Visibility != MatchVisibility.Public)
            return (null, Error(403, "MATCH_PRIVATE", "این بازی خصوصی است و فقط با دعوت قابل ورود است"));

        var now = DateTime.UtcNow;
        if (match.RegistrationDeadline is not null && match.RegistrationDeadline <= now)
            return (null, Error(409, "REGISTRATION_CLOSED", "مهلت ثبت‌نام تمام شده است"));
        if (match.CreatorPlayerProfileId == profileId)
            return (null, Error(409, "ALREADY_PARTICIPANT", "شما سازنده این بازی هستید"));

        var existing = match.Participants.FirstOrDefault(p => p.PlayerProfileId == profileId);
        if (existing is not null && Active.Contains(existing.Status))
            return (null, Error(409, "ALREADY_PARTICIPANT", "شما قبلاً در این بازی ثبت‌نام کرده‌اید"));
        if (existing is not null && existing.Status is MatchParticipantStatus.Rejected or MatchParticipantStatus.Removed)
            return (null, Error(403, "NOT_ALLOWED", "امکان ورود دوباره به این بازی وجود ندارد"));

        var creatorId = match.CreatorPlayerProfileId;
        var blocked = await Db.PlayerBlocks.AnyAsync(b =>
            (b.BlockerProfileId == profileId && b.BlockedProfileId == creatorId) ||
            (b.BlockerProfileId == creatorId && b.BlockedProfileId == profileId), ct);
        if (blocked) return (null, Error(403, "BLOCKED", "امکان ورود به این بازی وجود ندارد"));

        if (!skipRulesAndApproval && match.Rule is { } rule)
        {
            var player = await Db.PlayerProfiles.AsNoTracking().Where(p => p.Id == profileId)
                .Select(p => new { p.SkillLevel, Gender = p.User.Gender }).FirstAsync(ct);

            if (rule.RequiredGender is not null && rule.RequiredGender != player.Gender)
                return (null, Error(403, "RULE_GENDER", "جنسیت شما با شرایط این بازی نمی‌خواند"));

            if (rule.MinSkillLevel is not null || rule.MaxSkillLevel is not null)
            {
                if (player.SkillLevel is null)
                    return (null, Error(400, "SKILL_LEVEL_REQUIRED", "ابتدا سطح بازی خود را در پروفایل ثبت کنید"));
                if ((rule.MinSkillLevel is not null && player.SkillLevel < rule.MinSkillLevel)
                    || (rule.MaxSkillLevel is not null && player.SkillLevel > rule.MaxSkillLevel))
                    return (null, Error(403, "RULE_SKILL", "سطح شما با شرایط این بازی نمی‌خواند"));
            }
        }

        var accepted = match.Participants.Count(p => p.Status == MatchParticipantStatus.Accepted);
        MatchParticipantStatus status;
        if (accepted >= Capacity(match)) status = MatchParticipantStatus.Waitlisted;
        else if (skipRulesAndApproval || match.JoinMode == MatchJoinMode.Automatic) status = MatchParticipantStatus.Accepted;
        else status = MatchParticipantStatus.Pending;

        var participant = existing ?? new MatchParticipant { PlayerProfileId = profileId };
        participant.Status = status;
        participant.JoinSource = source;
        participant.JoinedAt = now;
        participant.LeftAt = null;
        participant.RejectionReason = null;
        participant.AcceptedAt = status == MatchParticipantStatus.Accepted ? now : null;
        if (existing is null) match.Participants.Add(participant);

        SyncFullStatus(match, accepted + (status == MatchParticipantStatus.Accepted ? 1 : 0));
        return (participant, null);
    }

    // اولین نفر لیست انتظار جای خالی‌شده را می‌گیرد
    private static void PromoteWaitlist(Match match)
    {
        var accepted = match.Participants.Count(p => p.Status == MatchParticipantStatus.Accepted);
        if (accepted >= Capacity(match)) return;

        var next = match.Participants.Where(p => p.Status == MatchParticipantStatus.Waitlisted)
            .OrderBy(p => p.JoinedAt).FirstOrDefault();
        if (next is null) return;

        next.Status = MatchParticipantStatus.Accepted;
        next.AcceptedAt = DateTime.UtcNow;
    }

    private static void SyncFullStatus(Match match, int accepted)
    {
        var cap = Capacity(match);
        if (match.Status == MatchStatus.Recruiting && accepted >= cap) match.Status = MatchStatus.Full;
        else if (match.Status == MatchStatus.Full && accepted < cap) match.Status = MatchStatus.Recruiting;
    }

    private static string Hash(string token)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private async Task<ObjectResult?> ValidateAsync(MatchUpsertDto dto, int? acceptedCount, CancellationToken ct)
    {
        if (dto.MinPlayers > dto.MaxPlayers)
            return Error(400, "INVALID_PLAYERS", "حداقل بازیکن نمی‌تواند از حداکثر بیشتر باشد");
        if (dto.RequiredPlayersCount > dto.MaxPlayers - 1)
            return Error(400, "INVALID_REQUIRED_PLAYERS", "تعداد بازیکن موردنیاز از ظرفیت بیشتر است");
        if (acceptedCount is int accepted && accepted > (dto.MaxPlayers < 1 + dto.RequiredPlayersCount ? dto.MaxPlayers : 1 + dto.RequiredPlayersCount))
            return Error(400, "CAPACITY_BELOW_ACCEPTED", "ظرفیت کمتر از تعداد بازیکنان تأییدشده است");

        var now = DateTime.UtcNow;
        if (dto.PreferredStartAt is not null && dto.PreferredStartAt <= now)
            return Error(400, "INVALID_START", "زمان شروع باید در آینده باشد");
        if (dto.PreferredStartAt is not null && dto.PreferredEndAt is not null && dto.PreferredEndAt <= dto.PreferredStartAt)
            return Error(400, "INVALID_END", "زمان پایان باید بعد از شروع باشد");

        if (dto.Rule is { } r)
        {
            if (r.MinAge is not null && r.MaxAge is not null && r.MinAge > r.MaxAge)
                return Error(400, "INVALID_AGE_RULE", "بازه سنی معتبر نیست");
            if (r.MinSkillLevel is not null && r.MaxSkillLevel is not null && r.MinSkillLevel > r.MaxSkillLevel)
                return Error(400, "INVALID_SKILL_RULE", "بازه سطح مهارت معتبر نیست");
        }

        if (dto.CityId is int cityId && !await Db.Cities.AnyAsync(c => c.Id == cityId && c.IsActive, ct))
            return Error(400, "INVALID_CITY", "شهر معتبر نیست");
        if (dto.ClubId is int clubId && !await Db.Clubs.AnyAsync(c => c.Id == clubId && c.IsActive && c.Status == ClubStatus.Approved, ct))
            return Error(400, "INVALID_CLUB", "باشگاه معتبر نیست");
        return null;
    }

    private static void Apply(Match match, MatchUpsertDto dto)
    {
        match.Title = dto.Title.Trim();
        match.Description = dto.Description;
        match.Visibility = dto.Visibility;
        match.JoinMode = dto.JoinMode;
        match.UnfilledPolicy = dto.UnfilledPolicy;
        match.CostSplitType = dto.CostSplitType;
        match.TotalCost = dto.TotalCost;
        match.RequiredPlayersCount = dto.RequiredPlayersCount;
        match.MinPlayers = dto.MinPlayers;
        match.MaxPlayers = dto.MaxPlayers;
        match.RegistrationDeadline = dto.RegistrationDeadline;
        match.PaymentDeadline = dto.PaymentDeadline;
        match.PreferredStartAt = dto.PreferredStartAt;
        match.PreferredEndAt = dto.PreferredEndAt;
        match.CityId = dto.CityId;
        match.ClubId = dto.ClubId;

        if (dto.Rule is null) { match.Rule = null; return; }
        match.Rule ??= new MatchRule();
        match.Rule.MinAge = dto.Rule.MinAge;
        match.Rule.MaxAge = dto.Rule.MaxAge;
        match.Rule.RequiredGender = dto.Rule.RequiredGender;
        match.Rule.MinSkillLevel = dto.Rule.MinSkillLevel;
        match.Rule.MaxSkillLevel = dto.Rule.MaxSkillLevel;
        match.Rule.Description = dto.Rule.Description;
    }
}
