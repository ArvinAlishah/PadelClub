using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Api;
using PadelClub.Data;
using PadelClub.Enums;
using PadelClub.Services;
using PadelPlatform.Domain.Enums;

namespace PadelClub.Controllers;

public record ShareDto(int ParticipantId, int PlayerProfileId, string Name, bool IsCreator, decimal? ShareAmount, decimal PaidAmount);

public sealed class ShareItemDto
{
    public int ParticipantId { get; set; }
    [Range(0, 1_000_000_000)] public decimal Amount { get; set; }
}

public sealed class SharesUpdateDto
{
    [Required] public List<ShareItemDto> Shares { get; set; } = new();
}

// تقسیم هزینه مچ؛ فقط برای مچ‌هایی که زمینشان با پرداخت تقسیمی رزرو شده
[Route("api/matches/{matchId:int}")]
public class MatchPaymentsController : ApiControllerBase
{
    private readonly BookingService _bookings;

    public MatchPaymentsController(AppDbContext db, BookingService bookings) : base(db) => _bookings = bookings;

    // سازنده سهم همه را می‌بیند؛ شرکت‌کننده فقط سهم خودش را
    [HttpGet("shares")]
    public async Task<ActionResult<List<ShareDto>>> GetShares(int matchId, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var match = await Db.Matches.AsNoTracking().Include(m => m.Participants)
            .FirstOrDefaultAsync(m => m.Id == matchId && m.IsActive, ct);
        if (match is null) return NotFound();
        if (match.CreatorPlayerProfileId != me && !match.Participants.Any(p => p.PlayerProfileId == me)) return NotFound();

        var accepted = match.Participants.Where(p => p.Status == MatchParticipantStatus.Accepted).ToList();
        var ids = accepted.Select(p => p.Id).ToList();
        var paidByParticipant = await Db.MatchPayments.Where(p => ids.Contains(p.MatchParticipantId) && p.Status == MatchPaymentStatus.Paid)
            .GroupBy(p => p.MatchParticipantId).Select(g => new { Id = g.Key, Sum = g.Sum(x => x.Amount) }).ToListAsync(ct);
        var profileIds = accepted.Select(a => a.PlayerProfileId).ToList();
        var names = await Db.PlayerProfiles.Where(p => profileIds.Contains(p.Id))
            .Select(p => new { p.Id, Name = p.User.Name + " " + p.User.LastName }).ToListAsync(ct);

        var rows = accepted.Select(p => new ShareDto(p.Id, p.PlayerProfileId,
            names.FirstOrDefault(n => n.Id == p.PlayerProfileId)?.Name ?? "",
            p.PlayerProfileId == match.CreatorPlayerProfileId,
            p.PlayerProfileId == match.CreatorPlayerProfileId ? null : BookingService.GetShare(match, p),
            paidByParticipant.FirstOrDefault(x => x.Id == p.Id)?.Sum ?? 0m)).ToList();

        return match.CreatorPlayerProfileId == me ? rows : rows.Where(r => r.PlayerProfileId == me).ToList();
    }

    // تعیین سهم دلخواه توسط سازنده؛ سهم خودِ سازنده = کل منهای مجموع بقیه
    [HttpPut("shares")]
    public async Task<IActionResult> SetCustomShares(int matchId, SharesUpdateDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var match = await Db.Matches.Include(m => m.Participants).Include(m => m.CourtBooking)
            .FirstOrDefaultAsync(m => m.Id == matchId && m.IsActive, ct);
        if (match is null) return NotFound();
        if (match.CreatorPlayerProfileId != me) return Error(403, "FORBIDDEN", "فقط سازنده می‌تواند سهم‌ها را تعیین کند");
        if (match.CostSplitType != MatchCostSplitType.Custom) return Error(409, "NOT_CUSTOM", "این مچ تقسیم دلخواه ندارد");

        var booking = match.CourtBooking;
        if (booking is null || booking.PaymentMode != BookingPaymentMode.SplitPayment)
            return Error(409, "NO_SPLIT_PAYMENT", "ابتدا زمین را با پرداخت تقسیمی رزرو کنید");

        var others = match.Participants.Where(p => p.Status == MatchParticipantStatus.Accepted && p.PlayerProfileId != me).ToList();
        if (dto.Shares.Count != others.Count || dto.Shares.Select(s => s.ParticipantId).Except(others.Select(o => o.Id)).Any())
            return Error(400, "INVALID_SHARES", "برای همه بازیکنان تأییدشده باید سهم تعیین شود");

        var sum = dto.Shares.Sum(s => s.Amount);
        var creatorShare = match.TotalCost - sum;
        if (creatorShare < booking.MinimumRequiredPayment)
            return Error(400, "CREATOR_SHARE_TOO_LOW", "سهم سازنده نمی‌تواند از حداقل پیش‌پرداخت رزرو کمتر شود");

        // سهم کسی که قبلاً پرداخت کرده قابل تغییر نیست
        var ids = others.Select(o => o.Id).ToList();
        var paidIds = await Db.MatchPayments.Where(p => ids.Contains(p.MatchParticipantId) && p.Status == MatchPaymentStatus.Paid)
            .Select(p => p.MatchParticipantId).Distinct().ToListAsync(ct);
        if (dto.Shares.Any(s => paidIds.Contains(s.ParticipantId) && others.First(o => o.Id == s.ParticipantId).ShareAmount != s.Amount))
            return Error(409, "SHARE_LOCKED", "سهم بازیکنی که پرداخت کرده قابل تغییر نیست");

        foreach (var s in dto.Shares) others.First(o => o.Id == s.ParticipantId).ShareAmount = s.Amount;

        var bookerParticipant = await Db.BookingParticipants
            .FirstAsync(p => p.CourtBookingId == booking.Id && p.PlayerProfileId == me, ct);
        bookerParticipant.ShareAmount = creatorShare;

        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- پرداخت سهم من ----------
    [HttpPost("pay")]
    public async Task<ActionResult<PayResultDto>> Pay(int matchId, PayDto dto, CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var result = await _bookings.PayMatchShareAsync(CurrentUserId, profileId, matchId, dto, ct);
        return result.Ok ? result.Value! : Error(result.Status, result.Code!, result.Message!);
    }
}
