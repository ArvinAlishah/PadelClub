using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/wallet")]
public class WalletController : ApiControllerBase
{
    private const decimal DailyWithdrawalLimit = 100_000_000;

    private readonly WalletService _wallets;
    private readonly PaymentService _payments;
    private readonly TimeProvider _time;

    public WalletController(AppDbContext db, WalletService wallets, PaymentService payments, TimeProvider? time = null) : base(db)
    {
        _wallets = wallets; _payments = payments; _time = time ?? TimeProvider.System;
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

    // جزئیات کامل یک ردیف دفتر؛ ردیف ناموجود یا متعلق به کیف پول دیگری = 404
    [HttpGet("transactions/{ledgerItemId:int}")]
    public async Task<ActionResult<LedgerEntryDetailDto>> LedgerDetail(int ledgerItemId, CancellationToken ct)
    {
        var wallet = await _wallets.GetOrCreateAsync(CurrentUserId, ct);
        var entry = await Db.LedgerEntries.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == ledgerItemId && l.WalletId == wallet.Id, ct);
        if (entry is null) return Error(404, "LEDGER_NOT_FOUND", "تراکنش یافت نشد");

        return Ok(new LedgerEntryDetailDto(entry.Id, entry.Type, entry.Direction, entry.Amount, entry.BalanceAfter,
            entry.ReferenceType, entry.ReferenceId, entry.IdempotencyKey, entry.Description, entry.CreatedAt));
    }

    // ---------- شارژ از درگاه ----------
    [HttpPost("topup")]
    public async Task<ActionResult<TopUpResultDto>> TopUp(TopUpDto dto, CancellationToken ct)
    {
        var wallet = await _wallets.GetOrCreateAsync(CurrentUserId, ct);

        // ابتدا رکورد Pending ذخیره می‌شود تا در صورت خطای درگاه پرداخت گم نشود
        var topUp = new WalletTopUp
        {
            WalletId = wallet.Id, Amount = dto.Amount, Status = TopUpStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };
        Db.WalletTopUps.Add(topUp);
        await Db.SaveChangesAsync(ct);

        var req = await _payments.RequestAsync(dto.Amount, "شارژ کیف پول", ct);
        if (!req.Success)
        {
            topUp.Status = TopUpStatus.Failed;
            await Db.SaveChangesAsync(ct);
            return Error(502, "GATEWAY_ERROR", req.Error ?? "خطا در اتصال به درگاه");
        }

        topUp.Authority = req.Authority;
        topUp.Gateway = _payments.GatewayName;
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

        // سقف روزانه بر مبنای «روز تقویمی تهران» است؛ تاریخ UTC در ساعت ۰۳:۳۰ تهران عوض می‌شود
        var now = DateTime.UtcNow;
        var (dayStartUtc, dayEndUtc) = SlotService.LocalDayBoundsUtc(now, SlotService.IranTimeZone);
        var today = await Db.WithdrawalRequests.Where(w => w.WalletId == wallet.Id
                && w.CreatedAt >= dayStartUtc && w.CreatedAt < dayEndUtc
                && w.Status != WithdrawalStatus.Rejected && w.Status != WithdrawalStatus.Failed)
            .SumAsync(w => (decimal?)w.Amount, ct) ?? 0m;
        if (today + dto.Amount > DailyWithdrawalLimit)
            return Error(409, "DAILY_LIMIT", "سقف برداشت روزانه تمام شده است");

        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var request = new WithdrawalRequest
        {
            WalletId = wallet.Id, Amount = dto.Amount, Iban = iban, Status = WithdrawalStatus.Pending, CreatedAt = now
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
    [HttpGet("withdrawals/pending"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<List<WithdrawalDto>> Pending(CancellationToken ct)
        => await Db.WithdrawalRequests.AsNoTracking()
            .Where(w => w.Status == WithdrawalStatus.Pending || w.Status == WithdrawalStatus.Approved)
            .OrderBy(w => w.Id)
            .Select(w => new WithdrawalDto(w.Id, w.Amount, w.Iban, w.Status, w.RejectionReason, w.TrackingCode, w.CreatedAt, w.PaidAt))
            .ToListAsync(ct);

    [HttpPost("withdrawals/{id:int}/approve"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Approve(int id, CancellationToken ct)
    {
        var w = await Db.WithdrawalRequests.FirstOrDefaultAsync(x => x.Id == id && x.Status == WithdrawalStatus.Pending, ct);
        if (w is null) return NotFound();

        w.Status = WithdrawalStatus.Approved;
        w.ReviewedByUserId = CurrentUserId;
        w.ReviewedAt = DateTime.UtcNow;
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "wallet.withdrawal.approve", "WithdrawalRequest", w.Id.ToString(),
            AuditLogFactory.Json(new { status = WithdrawalStatus.Pending }),
            AuditLogFactory.Json(new { status = w.Status, amount = w.Amount, reviewedByUserId = CurrentUserId }),
            HttpContext, _time));
        await NotifyOwnerAsync(w, "درخواست برداشت شما تأیید شد و در صف واریز است", ct);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // پس از واریز بانکی: مبلغ قفل‌شده از سیستم خارج می‌شود
    [HttpPost("withdrawals/{id:int}/paid"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> MarkPaid(int id, WithdrawalPaidDto dto, CancellationToken ct)
    {
        var w = await Db.WithdrawalRequests.FirstOrDefaultAsync(x => x.Id == id && x.Status == WithdrawalStatus.Approved, ct);
        if (w is null) return NotFound();
        var wallet = await Db.Wallets.FirstAsync(x => x.Id == w.WalletId, ct);

        var previousLocked = wallet.LockedBalance;
        wallet.LockedBalance -= w.Amount;
        w.Status = WithdrawalStatus.Paid;
        w.TrackingCode = dto.TrackingCode;
        w.PaidAt = DateTime.UtcNow;
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "wallet.withdrawal.paid", "WithdrawalRequest", w.Id.ToString(),
            AuditLogFactory.Json(new { status = WithdrawalStatus.Approved, lockedBalance = previousLocked, trackingCode = (string?)null }),
            AuditLogFactory.Json(new { status = w.Status, amount = w.Amount, lockedBalance = wallet.LockedBalance, trackingCode = dto.TrackingCode }),
            HttpContext, _time));
        await NotifyOwnerAsync(w, $"مبلغ {w.Amount:N0} تومان واریز شد. کد پیگیری: {dto.TrackingCode}", ct);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // رد: مبلغ از LockedBalance به موجودی برمی‌گردد
    [HttpPost("withdrawals/{id:int}/reject"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Reject(int id, WithdrawalRejectDto dto, CancellationToken ct)
    {
        var w = await Db.WithdrawalRequests.FirstOrDefaultAsync(x => x.Id == id
            && (x.Status == WithdrawalStatus.Pending || x.Status == WithdrawalStatus.Approved), ct);
        if (w is null) return NotFound();
        var wallet = await Db.Wallets.FirstAsync(x => x.Id == w.WalletId, ct);
        var previousStatus = w.Status;
        var previousLocked = wallet.LockedBalance;

        wallet.LockedBalance -= w.Amount;
        await _wallets.CreditOnceAsync(wallet, w.Amount, LedgerEntryType.Withdrawal, "WithdrawalRequest", w.Id,
            $"withdraw-reversal:{w.Id}", "بازگشت مبلغ درخواست برداشت ردشده", ct);

        w.Status = WithdrawalStatus.Rejected;
        w.RejectionReason = dto.Reason;
        w.ReviewedByUserId = CurrentUserId;
        w.ReviewedAt = DateTime.UtcNow;
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, "wallet.withdrawal.reject", "WithdrawalRequest", w.Id.ToString(),
            AuditLogFactory.Json(new { status = previousStatus, lockedBalance = previousLocked }),
            AuditLogFactory.Json(new { status = w.Status, amount = w.Amount, lockedBalance = wallet.LockedBalance, rejectionReason = dto.Reason }),
            HttpContext, _time));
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
