using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Api;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;

namespace PadelClub.Controllers;

public record WalletDto(decimal Balance, decimal LockedBalance);
public record LedgerItemDto(int Id, LedgerEntryType Type, LedgerDirection Direction, decimal Amount, decimal BalanceAfter,
    string? Description, DateTime CreatedAt);
public record TopUpResultDto(int TopUpId, string RedirectUrl);
public record WithdrawalDto(int Id, decimal Amount, string Iban, WithdrawalStatus Status, string? RejectionReason,
    string? TrackingCode, DateTime CreatedAt, DateTime? PaidAt);

public sealed class TopUpDto
{
    [Range(10_000, 50_000_000)] public decimal Amount { get; set; }
}

public sealed class WithdrawalCreateDto
{
    [Range(50_000, 50_000_000)] public decimal Amount { get; set; }
}

public sealed class WithdrawalPaidDto
{
    [Required, MaxLength(100)] public string TrackingCode { get; set; } = null!;
}

public sealed class WithdrawalRejectDto
{
    [Required, MaxLength(1000)] public string Reason { get; set; } = null!;
}

[Route("api/wallet")]
public class WalletController : ApiControllerBase
{
    private const decimal DailyWithdrawalLimit = 100_000_000;

    private readonly WalletService _wallets;
    private readonly PaymentService _payments;

    public WalletController(AppDbContext db, WalletService wallets, PaymentService payments) : base(db)
    {
        _wallets = wallets; _payments = payments;
    }

    [HttpGet]
    public async Task<WalletDto> Get(CancellationToken ct)
    {
        var w = await _wallets.GetOrCreateAsync(CurrentUserId, ct);
        return new WalletDto(w.Balance, w.LockedBalance);
    }

    [HttpGet("ledger")]
    public async Task<PagedResult<LedgerItemDto>> Ledger([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var wallet = await _wallets.GetOrCreateAsync(CurrentUserId, ct);
        var query = Db.LedgerEntries.AsNoTracking().Where(l => l.WalletId == wallet.Id);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(l => l.Id).Skip((p - 1) * size).Take(size)
            .Select(l => new LedgerItemDto(l.Id, l.Type, l.Direction, l.Amount, l.BalanceAfter, l.Description, l.CreatedAt))
            .ToListAsync(ct);
        return new PagedResult<LedgerItemDto>(items, total, p, size);
    }

    // ---------- شارژ از درگاه ----------
    [HttpPost("topup")]
    public async Task<ActionResult<TopUpResultDto>> TopUp(TopUpDto dto, CancellationToken ct)
    {
        var wallet = await _wallets.GetOrCreateAsync(CurrentUserId, ct);
        var req = await _payments.RequestAsync(dto.Amount, "شارژ کیف پول", ct);
        if (!req.Success) return Error(502, "GATEWAY_ERROR", req.Error ?? "خطا در اتصال به درگاه");

        var topUp = new WalletTopUp
        {
            WalletId = wallet.Id, Amount = dto.Amount, Status = TopUpStatus.Pending,
            Gateway = _payments.GatewayName, Authority = req.Authority, CreatedAt = DateTime.UtcNow
        };
        Db.WalletTopUps.Add(topUp);
        await Db.SaveChangesAsync(ct);
        return new TopUpResultDto(topUp.Id, req.PaymentUrl!);
    }

    // ---------- درخواست برداشت ----------
    // مبلغ فوراً از موجودی قابل استفاده کم و در LockedBalance نگه داشته می‌شود
    [HttpPost("withdrawals")]
    public async Task<ActionResult<WithdrawalDto>> RequestWithdrawal(WithdrawalCreateDto dto, CancellationToken ct)
    {
        var uid = CurrentUserId;

        // شبا فقط از KYC تأییدشده خوانده می‌شود، نه از ورودی کاربر
        var iban = await Db.KycDocuments.Where(k => k.UserId == uid && k.Status == KycStatus.Approved)
            .OrderByDescending(k => k.Id).Select(k => k.Iban).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(iban))
            return Error(403, "KYC_REQUIRED", "برای برداشت ابتدا باید احراز هویت و شبای شما تأیید شود");

        var wallet = await _wallets.GetOrCreateAsync(uid, ct);

        var since = DateTime.UtcNow.Date;
        var today = await Db.WithdrawalRequests.Where(w => w.WalletId == wallet.Id && w.CreatedAt >= since
                && w.Status != WithdrawalStatus.Rejected && w.Status != WithdrawalStatus.Failed)
            .SumAsync(w => (decimal?)w.Amount, ct) ?? 0m;
        if (today + dto.Amount > DailyWithdrawalLimit)
            return Error(409, "DAILY_LIMIT", "سقف برداشت روزانه تمام شده است");

        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var request = new WithdrawalRequest
        {
            WalletId = wallet.Id, Amount = dto.Amount, Iban = iban, Status = WithdrawalStatus.Pending, CreatedAt = DateTime.UtcNow
        };
        Db.WithdrawalRequests.Add(request);
        await Db.SaveChangesAsync(ct);

        if (!_wallets.TryDebit(wallet, dto.Amount, LedgerEntryType.Withdrawal, "WithdrawalRequest", request.Id, $"withdraw:{request.Id}", "درخواست برداشت"))
            return Error(402, "INSUFFICIENT_BALANCE", "موجودی کافی نیست");   // بدون Commit: درخواست هم برگردانده می‌شود

        wallet.LockedBalance += dto.Amount;
        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ToDto(request);
    }

    [HttpGet("withdrawals")]
    public async Task<List<WithdrawalDto>> MyWithdrawals(CancellationToken ct)
    {
        var wallet = await _wallets.GetOrCreateAsync(CurrentUserId, ct);
        return await Db.WithdrawalRequests.AsNoTracking().Where(w => w.WalletId == wallet.Id)
            .OrderByDescending(w => w.Id)
            .Select(w => new WithdrawalDto(w.Id, w.Amount, w.Iban, w.Status, w.RejectionReason, w.TrackingCode, w.CreatedAt, w.PaidAt))
            .ToListAsync(ct);
    }

    // ---------- ادمین ----------
    [HttpGet("withdrawals/pending"), Authorize(Roles = "Admin,SuperAdmin")]
    public async Task<List<WithdrawalDto>> Pending(CancellationToken ct)
        => await Db.WithdrawalRequests.AsNoTracking()
            .Where(w => w.Status == WithdrawalStatus.Pending || w.Status == WithdrawalStatus.Approved)
            .OrderBy(w => w.Id)
            .Select(w => new WithdrawalDto(w.Id, w.Amount, w.Iban, w.Status, w.RejectionReason, w.TrackingCode, w.CreatedAt, w.PaidAt))
            .ToListAsync(ct);

    [HttpPost("withdrawals/{id:int}/approve"), Authorize(Roles = "Admin,SuperAdmin")]
    public async Task<IActionResult> Approve(int id, CancellationToken ct)
    {
        var w = await Db.WithdrawalRequests.FirstOrDefaultAsync(x => x.Id == id && x.Status == WithdrawalStatus.Pending, ct);
        if (w is null) return NotFound();

        w.Status = WithdrawalStatus.Approved;
        w.ReviewedByUserId = CurrentUserId;
        w.ReviewedAt = DateTime.UtcNow;
        await NotifyOwnerAsync(w, "درخواست برداشت شما تأیید شد و در صف واریز است", ct);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // پس از واریز بانکی: مبلغ قفل‌شده از سیستم خارج می‌شود
    [HttpPost("withdrawals/{id:int}/paid"), Authorize(Roles = "Admin,SuperAdmin")]
    public async Task<IActionResult> MarkPaid(int id, WithdrawalPaidDto dto, CancellationToken ct)
    {
        var w = await Db.WithdrawalRequests.FirstOrDefaultAsync(x => x.Id == id && x.Status == WithdrawalStatus.Approved, ct);
        if (w is null) return NotFound();
        var wallet = await Db.Wallets.FirstAsync(x => x.Id == w.WalletId, ct);

        wallet.LockedBalance -= w.Amount;
        w.Status = WithdrawalStatus.Paid;
        w.TrackingCode = dto.TrackingCode;
        w.PaidAt = DateTime.UtcNow;
        await NotifyOwnerAsync(w, $"مبلغ {w.Amount:N0} تومان واریز شد. کد پیگیری: {dto.TrackingCode}", ct);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // رد: مبلغ از LockedBalance به موجودی برمی‌گردد
    [HttpPost("withdrawals/{id:int}/reject"), Authorize(Roles = "Admin,SuperAdmin")]
    public async Task<IActionResult> Reject(int id, WithdrawalRejectDto dto, CancellationToken ct)
    {
        var w = await Db.WithdrawalRequests.FirstOrDefaultAsync(x => x.Id == id
            && (x.Status == WithdrawalStatus.Pending || x.Status == WithdrawalStatus.Approved), ct);
        if (w is null) return NotFound();
        var wallet = await Db.Wallets.FirstAsync(x => x.Id == w.WalletId, ct);

        wallet.LockedBalance -= w.Amount;
        await _wallets.CreditOnceAsync(wallet, w.Amount, LedgerEntryType.Withdrawal, "WithdrawalRequest", w.Id,
            $"withdraw-reversal:{w.Id}", "بازگشت مبلغ درخواست برداشت ردشده", ct);

        w.Status = WithdrawalStatus.Rejected;
        w.RejectionReason = dto.Reason;
        w.ReviewedByUserId = CurrentUserId;
        w.ReviewedAt = DateTime.UtcNow;
        await NotifyOwnerAsync(w, $"درخواست برداشت شما رد شد: {dto.Reason}", ct);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task NotifyOwnerAsync(WithdrawalRequest w, string body, CancellationToken ct)
    {
        var userId = await Db.Wallets.Where(x => x.Id == w.WalletId).Select(x => x.UserId).FirstAsync(ct);
        Notifier.Add(Db, userId, NotificationType.Withdrawal, "درخواست برداشت", body);
    }

    private static WithdrawalDto ToDto(WithdrawalRequest w)
        => new(w.Id, w.Amount, w.Iban, w.Status, w.RejectionReason, w.TrackingCode, w.CreatedAt, w.PaidAt);
}
