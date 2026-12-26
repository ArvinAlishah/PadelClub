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

    public PaymentsController(AppDbContext db, PaymentService payments, BookingService bookings,
        WalletService wallets, OrderService orders) : base(db)
    {
        _payments = payments; _bookings = bookings; _wallets = wallets; _orders = orders;
    }

    // خطای شبکه یعنی نتیجه هنوز نامشخص است، نه ناموفق
    private string ResultUrl(string purpose, int id, bool success, GatewayVerifyResult? verified)
        => verified is { Error: "NETWORK" }
            ? _payments.PendingUrl(purpose, id)
            : _payments.FrontendUrl(purpose, id, success);

    [HttpGet("callback"), AllowAnonymous]
    public async Task<IActionResult> Callback([FromQuery] string? authority, [FromQuery] string? status, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(authority)) return Redirect(_payments.FrontendUrl("unknown", 0, false));
        var ok = string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase);

        // خواندن اولیه بیرون از تراکنش؛ HTTP درگاه هرگز داخل تراکنش Serializable اجرا نمی‌شود
        var paymentInfo = await Db.Payments.AsNoTracking().Where(p => p.Authority == authority)
            .Select(p => new { p.Id, p.Amount, p.Status, TargetId = p.BookingParticipant.CourtBookingId }).FirstOrDefaultAsync(ct);
        if (paymentInfo is not null)
        {
            if (paymentInfo.Status != PaymentStatus.Pending)
                return Redirect(_payments.FrontendUrl("booking", paymentInfo.TargetId, paymentInfo.Status == PaymentStatus.Successful));

            var verified = ok ? await _payments.VerifyAsync(authority, paymentInfo.Amount, ct) : null;

            await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var payment = await Db.Payments.FirstOrDefaultAsync(p => p.Id == paymentInfo.Id, ct);
            if (payment is null || payment.Status != PaymentStatus.Pending)
            {
                await tx.RollbackAsync(ct);
                return Redirect(_payments.FrontendUrl("booking", paymentInfo.TargetId, payment?.Status == PaymentStatus.Successful));
            }

            if (verified is { Success: true }) await _bookings.OnBookingPaymentVerifiedAsync(payment, verified.RefId, ct);
            else if (verified is not { Error: "NETWORK" }) payment.Status = PaymentStatus.Failed;
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(ResultUrl("booking", paymentInfo.TargetId, verified is { Success: true }, verified));
        }

        var matchInfo = await Db.MatchPayments.AsNoTracking().Where(p => p.Authority == authority)
            .Select(p => new { p.Id, p.Amount, p.Status, TargetId = p.MatchParticipant.MatchId }).FirstOrDefaultAsync(ct);
        if (matchInfo is not null)
        {
            if (matchInfo.Status != MatchPaymentStatus.Pending)
                return Redirect(_payments.FrontendUrl("match", matchInfo.TargetId, matchInfo.Status == MatchPaymentStatus.Paid));

            var verified = ok ? await _payments.VerifyAsync(authority, matchInfo.Amount, ct) : null;

            await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var matchPayment = await Db.MatchPayments.FirstOrDefaultAsync(p => p.Id == matchInfo.Id, ct);
            if (matchPayment is null || matchPayment.Status != MatchPaymentStatus.Pending)
            {
                await tx.RollbackAsync(ct);
                return Redirect(_payments.FrontendUrl("match", matchInfo.TargetId, matchPayment?.Status == MatchPaymentStatus.Paid));
            }

            if (verified is { Success: true }) await _bookings.OnMatchPaymentVerifiedAsync(matchPayment, verified.RefId, ct);
            else if (verified is not { Error: "NETWORK" }) matchPayment.Status = MatchPaymentStatus.Failed;
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(ResultUrl("match", matchInfo.TargetId, verified is { Success: true }, verified));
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
            return Redirect(ResultUrl("topup", topUp.Id, verified is { Success: true }, verified));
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
            else if (verified is not { Error: "NETWORK" }) { order.Authority = null; order.Gateway = null; }   // کاربر می‌تواند دوباره پرداخت کند
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(ResultUrl("order", order.Id, success, verified));
        }

        return Redirect(_payments.FrontendUrl("unknown", 0, false));
    }
}
