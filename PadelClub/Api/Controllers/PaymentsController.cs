using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Api;
using PadelClub.Data;
using PadelClub.Enums;
using PadelPlatform.Domain.Enums;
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

    [HttpGet("callback"), AllowAnonymous]
    public async Task<IActionResult> Callback([FromQuery] string? authority, [FromQuery] string? status, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(authority)) return Redirect(_payments.FrontendUrl("unknown", 0, false));
        var ok = string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase);

        // دو بار صدا زدن Callback نباید دو بار اثر بگذارد
        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var payment = await Db.Payments.FirstOrDefaultAsync(p => p.Authority == authority, ct);
        if (payment is not null)
        {
            if (payment.Status != PaymentStatus.Pending) return Redirect(_payments.FrontendUrl("booking", payment.Id, payment.Status == PaymentStatus.Successful));
            var verified = ok ? await _payments.VerifyAsync(authority, payment.Amount, ct) : null;
            if (verified is { Success: true }) await _bookings.OnBookingPaymentVerifiedAsync(payment, verified.RefId, ct);
            else if (verified is not { Error: "NETWORK" }) payment.Status = PaymentStatus.Failed;
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(_payments.FrontendUrl("booking", payment.Id, verified is { Success: true }));
        }

        var matchPayment = await Db.MatchPayments.FirstOrDefaultAsync(p => p.Authority == authority, ct);
        if (matchPayment is not null)
        {
            if (matchPayment.Status != MatchPaymentStatus.Pending) return Redirect(_payments.FrontendUrl("match", matchPayment.Id, matchPayment.Status == MatchPaymentStatus.Paid));
            var verified = ok ? await _payments.VerifyAsync(authority, matchPayment.Amount, ct) : null;
            if (verified is { Success: true }) await _bookings.OnMatchPaymentVerifiedAsync(matchPayment, verified.RefId, ct);
            else if (verified is not { Error: "NETWORK" }) matchPayment.Status = MatchPaymentStatus.Failed;
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(_payments.FrontendUrl("match", matchPayment.Id, verified is { Success: true }));
        }

        var topUp = await Db.WalletTopUps.FirstOrDefaultAsync(t => t.Authority == authority, ct);
        if (topUp is not null)
        {
            if (topUp.Status != TopUpStatus.Pending) return Redirect(_payments.FrontendUrl("topup", topUp.Id, topUp.Status == TopUpStatus.Successful));
            var verified = ok ? await _payments.VerifyAsync(authority, topUp.Amount, ct) : null;
            if (verified is { Success: true }) await _wallets.SettleTopUpAsync(topUp, verified.RefId, ct);
            else if (verified is not { Error: "NETWORK" }) topUp.Status = TopUpStatus.Failed;
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(_payments.FrontendUrl("topup", topUp.Id, verified is { Success: true }));
        }

        var order = await Db.Orders.FirstOrDefaultAsync(o => o.Authority == authority, ct);
        if (order is not null)
        {
            if (order.Status != OrderStatus.Pending) return Redirect(_payments.FrontendUrl("order", order.Id, order.Status is OrderStatus.Paid or OrderStatus.Delivered));
            var verified = ok ? await _payments.VerifyAsync(authority, order.TotalAmount, ct) : null;
            var success = false;
            if (verified is { Success: true }) success = await _orders.SettlePaidAsync(order, verified.RefId, ct);
            else if (verified is not { Error: "NETWORK" }) { order.Authority = null; order.Gateway = null; }   // کاربر می‌تواند دوباره پرداخت کند
            await Db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Redirect(_payments.FrontendUrl("order", order.Id, success));
        }

        return Redirect(_payments.FrontendUrl("unknown", 0, false));
    }
}
