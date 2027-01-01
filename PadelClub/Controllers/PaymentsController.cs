using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Services;

namespace PadelClub.Controllers;

// برگشت کاربر از درگاه: همه نوع پرداخت (رزرو، سهم مچ، شارژ کیف پول، سفارش) از همین آدرس عبور می‌کند
[Route("api/payments")]
public class PaymentsController : ApiControllerBase
{
    private readonly PaymentService _payments;
    private readonly BookingService _bookings;
    private readonly WalletService _wallets;
    private readonly OrderService _orders;
    private readonly PaymentOrchestrator _orchestrator;

    public PaymentsController(AppDbContext db, PaymentService payments, BookingService bookings,
        WalletService wallets, OrderService orders, PaymentOrchestrator orchestrator) : base(db)
    {
        _payments = payments; _bookings = bookings; _wallets = wallets; _orders = orders; _orchestrator = orchestrator;
    }

    // وضعیت یک تراکنش برای صاحبش؛ تراکنش ناموجود یا متعلق به کاربر دیگر = 404 تا وجودش لو نرود
    [HttpGet("{id:int}")]
    public async Task<ActionResult<PaymentStatusDto>> GetStatus(int id, CancellationToken ct)
    {
        var tx = await Db.PaymentTransactions.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tx is null) return Error(404, "PAYMENT_NOT_FOUND", "پرداخت پیدا نشد");

        var isOwner = await IsTransactionOwnerAsync(tx, ct);
        if (!isOwner && !IsAdmin) return Error(404, "PAYMENT_NOT_FOUND", "پرداخت پیدا نشد");

        return Ok(new PaymentStatusDto
        {
            PaymentId = tx.Id,
            EntityType = tx.Kind.ToString(),
            EntityId = tx.ReferenceId,
            GatewayKey = tx.Gateway,
            Status = tx.Status.ToString(),
            AmountToman = tx.Amount,
            VerifiedAt = tx.VerifiedAt,
            CanRetry = tx.Status is PaymentTransactionStatus.Failed or PaymentTransactionStatus.TimedOut,
            ReferenceCode = tx.TrackingCode
        });
    }

    private Task<bool> IsTransactionOwnerAsync(PaymentTransaction tx, CancellationToken ct)
        => tx.Kind switch
        {
            PaymentTransactionKind.Order => Db.Orders.AnyAsync(o => o.Id == tx.ReferenceId && o.UserId == CurrentUserId, ct),
            PaymentTransactionKind.GroupPaymentShare => Db.GroupPayments.AnyAsync(
                g => g.Id == tx.ReferenceId &&
                     (g.CreatorUserId == CurrentUserId || g.Participants.Any(p => p.UserId == CurrentUserId)), ct),
            _ => Task.FromResult(false)
        };

    // رسید پرداخت برای نمایش/چاپ؛ فقط برای صاحب پرداخت، بدون هیچ راز درگاهی یا محتوای خام callback
    [HttpGet("{id:int}/receipt")]
    public async Task<ActionResult<PaymentReceiptDto>> Receipt(int id, CancellationToken ct)
    {
        var tx = await Db.PaymentTransactions.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tx is null) return Error(404, "PAYMENT_NOT_FOUND", "پرداخت پیدا نشد");

        var isOwner = await IsTransactionOwnerAsync(tx, ct);
        if (!isOwner && !IsAdmin) return Error(404, "PAYMENT_NOT_FOUND", "پرداخت پیدا نشد");

        var kindLabel = tx.Kind switch
        {
            PaymentTransactionKind.Order => "سفارش",
            PaymentTransactionKind.GroupPaymentShare => "سهم پرداخت گروهی",
            _ => "پرداخت"
        };
        var summary = tx.Status switch
        {
            PaymentTransactionStatus.Success => $"پرداخت {kindLabel} با کد پیگیری {tx.TrackingCode ?? "-"} تأیید شد",
            PaymentTransactionStatus.Failed or PaymentTransactionStatus.TimedOut => $"پرداخت {kindLabel} ناموفق بود",
            _ => $"پرداخت {kindLabel} در انتظار تأیید است"
        };

        return Ok(new PaymentReceiptDto(tx.Id, tx.TrackingCode, tx.Gateway, tx.Amount, tx.Status.ToString(),
            tx.Kind.ToString(), tx.ReferenceId, tx.VerifiedAt, summary));
    }

    [HttpGet("callback"), AllowAnonymous]
    public async Task<IActionResult> Callback([FromQuery] string? authority, [FromQuery] string? status, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(authority)) return Redirect(_payments.FrontendUrl("unknown", 0, false));
        var ok = string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase);

        // خواندن اولیه بیرون از تراکنش؛ HTTP درگاه هرگز داخل تراکنش Serializable اجرا نمی‌شود
        var paymentInfo = await Db.Payments.AsNoTracking().Where(p => p.Authority == authority)
            .Select(p => new { p.Id, p.Amount, p.Status }).FirstOrDefaultAsync(ct);
        if (paymentInfo is not null)
        {
            if (paymentInfo.Status != PaymentStatus.Pending)
                return Redirect(_payments.FrontendUrl("booking", paymentInfo.Id, paymentInfo.Status == PaymentStatus.Successful));

            var verified = ok ? await _payments.VerifyAsync(authority, paymentInfo.Amount, ct) : null;

            await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var payment = await Db.Payments.FirstOrDefaultAsync(p => p.Id == paymentInfo.Id, ct);
            if (payment is null || payment.Status != PaymentStatus.Pending)
            {
                await tx.RollbackAsync(ct);
                return Redirect(_payments.FrontendUrl("booking", paymentInfo.Id, payment?.Status == PaymentStatus.Successful));
            }

            if (verified is { Success: true }) await _bookings.OnBookingPaymentVerifiedAsync(payment, verified.RefId, ct);
            else if (verified is not { Error: "NETWORK" }) payment.Status = PaymentStatus.Failed;
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(_payments.FrontendUrl("booking", payment.Id, verified is { Success: true }));
        }

        var matchInfo = await Db.MatchPayments.AsNoTracking().Where(p => p.Authority == authority)
            .Select(p => new { p.Id, p.Amount, p.Status }).FirstOrDefaultAsync(ct);
        if (matchInfo is not null)
        {
            if (matchInfo.Status != MatchPaymentStatus.Pending)
                return Redirect(_payments.FrontendUrl("match", matchInfo.Id, matchInfo.Status == MatchPaymentStatus.Paid));

            var verified = ok ? await _payments.VerifyAsync(authority, matchInfo.Amount, ct) : null;

            await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var matchPayment = await Db.MatchPayments.FirstOrDefaultAsync(p => p.Id == matchInfo.Id, ct);
            if (matchPayment is null || matchPayment.Status != MatchPaymentStatus.Pending)
            {
                await tx.RollbackAsync(ct);
                return Redirect(_payments.FrontendUrl("match", matchInfo.Id, matchPayment?.Status == MatchPaymentStatus.Paid));
            }

            if (verified is { Success: true }) await _bookings.OnMatchPaymentVerifiedAsync(matchPayment, verified.RefId, ct);
            else if (verified is not { Error: "NETWORK" }) matchPayment.Status = MatchPaymentStatus.Failed;
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(_payments.FrontendUrl("match", matchPayment.Id, verified is { Success: true }));
        }

        var topUpInfo = await Db.WalletTopUps.AsNoTracking().Where(t => t.Authority == authority)
            .Select(t => new { t.Id, t.Amount, t.Status }).FirstOrDefaultAsync(ct);
        if (topUpInfo is not null)
        {
            if (topUpInfo.Status != TopUpStatus.Pending)
                return Redirect(_payments.FrontendUrl("topup", topUpInfo.Id, topUpInfo.Status == TopUpStatus.Successful));

            var verified = ok ? await _payments.VerifyAsync(authority, topUpInfo.Amount, ct) : null;

            await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var topUp = await Db.WalletTopUps.FirstOrDefaultAsync(t => t.Id == topUpInfo.Id, ct);
            if (topUp is null || topUp.Status != TopUpStatus.Pending)
            {
                await tx.RollbackAsync(ct);
                return Redirect(_payments.FrontendUrl("topup", topUpInfo.Id, topUp?.Status == TopUpStatus.Successful));
            }

            if (verified is { Success: true }) await _wallets.SettleTopUpAsync(topUp, verified.RefId, ct);
            else if (verified is not { Error: "NETWORK" }) topUp.Status = TopUpStatus.Failed;
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(_payments.FrontendUrl("topup", topUp.Id, verified is { Success: true }));
        }

        var orderInfo = await Db.Orders.AsNoTracking().Where(o => o.Authority == authority)
            .Select(o => new { o.Id, o.TotalAmount, o.Status }).FirstOrDefaultAsync(ct);
        if (orderInfo is not null)
        {
            if (orderInfo.Status != OrderStatus.Pending)
                return Redirect(_payments.FrontendUrl("order", orderInfo.Id, orderInfo.Status is OrderStatus.Paid or OrderStatus.Delivered));

            var verified = ok ? await _payments.VerifyAsync(authority, orderInfo.TotalAmount, ct) : null;

            await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var order = await Db.Orders.FirstOrDefaultAsync(o => o.Id == orderInfo.Id, ct);
            if (order is null || order.Status != OrderStatus.Pending)
            {
                await tx.RollbackAsync(ct);
                return Redirect(_payments.FrontendUrl("order", orderInfo.Id, order?.Status is OrderStatus.Paid or OrderStatus.Delivered));
            }

            var success = false;
            if (verified is { Success: true }) success = await _orders.SettlePaidAsync(order, verified.RefId, ct);
            else if (verified is not { Error: "NETWORK" })
            {
                await _orders.ReleaseCourtHoldsAsync(order, PadelClub.Enums.CourtBookingStatus.Expired, ct);
                order.Authority = null; order.Gateway = null;   // کاربر می‌تواند دوباره پرداخت کند
            }
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(_payments.FrontendUrl("order", order.Id, success));
        }

        // سهم پرداخت گروهی (دنگی): dispatch بر اساس authority ثبت‌شده روی participant
        var shareInfo = await Db.GroupPaymentParticipants.AsNoTracking().Where(p => p.Authority == authority)
            .Select(p => new { p.Id, p.ShareAmount, p.Status }).FirstOrDefaultAsync(ct);
        if (shareInfo is not null)
        {
            if (shareInfo.Status != GroupShareStatus.Pending)
                return Redirect(_payments.FrontendUrl("groupshare", shareInfo.Id, shareInfo.Status == GroupShareStatus.Paid));

            var verified = ok ? await _payments.VerifyAsync(authority, shareInfo.ShareAmount, ct) : null;

            await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var participant = await Db.GroupPaymentParticipants.Include(p => p.GroupPayment)
                .FirstOrDefaultAsync(p => p.Id == shareInfo.Id, ct);
            if (participant is null || participant.Status != GroupShareStatus.Pending)
            {
                await tx.RollbackAsync(ct);
                return Redirect(_payments.FrontendUrl("groupshare", shareInfo.Id, participant?.Status == GroupShareStatus.Paid));
            }

            if (verified is { Success: true })
            {
                participant.Status = GroupShareStatus.Paid;
                participant.TrackingCode = verified.RefId;
                participant.PaidAt = DateTime.UtcNow;
                if (participant.GroupPayment.Participants.All(p => p.Status == GroupShareStatus.Paid))
                {
                    participant.GroupPayment.Status = GroupPaymentStatus.Completed;
                    participant.GroupPayment.CompletedAt = DateTime.UtcNow;
                }
            }
            else if (verified is not { Error: "NETWORK" })
            {
                participant.Authority = null;   // کاربر می‌تواند دوباره پرداخت کند
                participant.Gateway = null;
            }
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(_payments.FrontendUrl("groupshare", participant.Id, verified is { Success: true }));
        }

        return Redirect(_payments.FrontendUrl("unknown", 0, false));
    }
}
