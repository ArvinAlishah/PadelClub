using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Services;

namespace PadelClub.Controllers;

// پرداخت گروهی سفارش (دنگی)
[Route("api/orders/{orderId:int}/group-payment")]
[Authorize]
public class GroupPaymentsController(AppDbContext db, GroupPaymentService groups, PaymentGatewayFactory factory,
    IOptions<PaymentOptions> options, IHostEnvironment env, IdempotencyService idempotency)
    : ApiControllerBase(db)
{
    private bool IsProduction => !env.IsDevelopment();

    [HttpPost]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<GroupPaymentDto>> Create(int orderId, CreateGroupPaymentDto dto, CancellationToken ct)
    {
        dto.OrderId = orderId;
        var result = await groups.CreateAsync(CurrentUserId, dto, ct);
        return result.Ok ? StatusCode(201, result.Value) : Error(result.Status, result.Code!, result.Message!);
    }

    [HttpGet("{groupPaymentId:int}")]
    public async Task<ActionResult<GroupPaymentDto>> Get(int orderId, int groupPaymentId, CancellationToken ct)
    {
        var result = await groups.GetForUserAsync(groupPaymentId, CurrentUserId, ct);
        return result.Ok && result.Value.OrderId == orderId
            ? Ok(result.Value)
            : Error(result.Status, result.Code!, result.Message!);
    }

    // پرداخت سهم خودم
    [HttpPost("{groupPaymentId:int}/pay")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<OrderPayResultDto>> PayShare(int orderId, int groupPaymentId, OrderPayDto dto, CancellationToken ct,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey)
    {
        var outcome = await idempotency.BeginAsync(CurrentUserId, $"group-share-pay:{orderId}:{groupPaymentId}", idempotencyKey,
            IdempotencyService.HashPayload(dto), ct);
        if (outcome.IsReplay) return IdempotencyService.ReplayResult(outcome.ReplayStatus!.Value, outcome.ReplayBody!);
        if (outcome.TooLong) return Error(400, "IDEMPOTENCY_KEY_TOO_LONG", "کلید Idempotency بیش از حد طولانی است");
        if (outcome.Conflict) return Error(409, "IDEMPOTENCY_KEY_CONFLICT", "این کلید Idempotency قبلاً با دادهٔ متفاوت استفاده شده است");

        var result = await PayShareCoreAsync(orderId, groupPaymentId, dto, ct);
        if (result.Value is { } okResult && outcome.Claim is not null)
            await idempotency.CompleteAsync(outcome.Claim, 200, okResult, ct);
        return result;
    }

    private async Task<ActionResult<OrderPayResultDto>> PayShareCoreAsync(int orderId, int groupPaymentId, OrderPayDto dto, CancellationToken ct)
    {
        var init = await groups.InitiateSharePaymentAsync(groupPaymentId, CurrentUserId, dto.Gateway, IsProduction, ct);
        if (!init.Ok) return Error(init.Status, init.Code!, init.Message!);

        IPaymentGateway gateway;
        try
        {
            gateway = factory.Resolve(dto.Gateway, isProduction: IsProduction);
        }
        catch (InvalidOperationException)
        {
            return Error(400, "INVALID_GATEWAY", "درگاه پرداخت انتخابی معتبر نیست");
        }

        var share = init.Value;
        var req = await gateway.RequestAsync(share.ShareAmount, $"سهم پرداخت گروهی #{groupPaymentId}",
            options.Value.CallbackUrl, ct);
        if (!req.Success) return Error(502, "GATEWAY_ERROR", req.Error ?? "خطا در اتصال به درگاه");

        // ثبت authority روی participant برای dispatch callback
        var participant = await db.GroupPaymentParticipants
            .FirstOrDefaultAsync(p => p.GroupPaymentId == groupPaymentId && p.UserId == CurrentUserId, ct);
        if (participant is null) return NotFound();
        participant.Gateway = gateway.Name;
        participant.Authority = req.Authority;
        await db.SaveChangesAsync(ct);

        return new OrderPayResultDto("RedirectToGateway", req.PaymentUrl);
    }

    [HttpGet("by-token/{token}")]
    [AllowAnonymous]
    public async Task<ActionResult<InviteeGroupPaymentDto>> GetByToken(int orderId, string token, CancellationToken ct)
    {
        var result = await groups.GetByTokenAsync(orderId, token, CurrentUserId, ct);
        return result.Ok ? Ok(result.Value) : Error(result.Status, result.Code!, result.Message!);
    }

    [HttpPost("{groupPaymentId:int}/cancel")]
    public async Task<ActionResult<GroupPaymentDto>> Cancel(int orderId, int groupPaymentId, CancellationToken ct)
    {
        var result = await groups.CancelAsync(groupPaymentId, CurrentUserId, ct);
        return result.Ok && result.Value.OrderId == orderId
            ? Ok(result.Value)
            : Error(result.Status, result.Code!, result.Message!);
    }
}
