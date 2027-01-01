using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/cart")]
[Authorize]
public class CartController(AppDbContext db, CartService cart, IdempotencyService idempotency) : ApiControllerBase(db)
{
    [HttpGet]
    public async Task<ActionResult<CartDto>> Get(CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        return Ok(await cart.GetAsync(profileId, ct));
    }

    [HttpPost("merge")]
    public async Task<ActionResult<CartDto>> Merge(CartMergeDto dto, CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        return Ok(await cart.MergeGuestCartAsync(profileId, dto, ct));
    }

    [HttpDelete("items/{itemId:int}")]
    public async Task<IActionResult> Remove(int itemId, CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var result = await cart.RemoveItemAsync(profileId, itemId, ct);
        return result.Ok ? Ok(result.Value) : Error(result.Status, result.Code!, result.Message!);
    }

    [HttpPut("items/{itemId:int}/quantity")]
    public async Task<ActionResult<CartDto>> UpdateQuantity(int itemId, CartUpdateQuantityDto dto, CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var result = await cart.UpdateItemQuantityAsync(profileId, itemId, dto, ct);
        return result.Ok ? Ok(result.Value) : Error(result.Status, result.Code!, result.Message!);
    }

    [HttpDelete("items")]
    public async Task<IActionResult> Clear(CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var result = await cart.ClearAsync(profileId, ct);
        return result.Ok ? Ok(result.Value) : Error(result.Status, result.Code!, result.Message!);
    }

    [HttpGet("preview")]
    public async Task<ActionResult<CartHeaderPreviewDto>> HeaderPreview(CancellationToken ct)
        => Ok(await cart.HeaderPreviewAsync(await GetOrCreateMyProfileIdAsync(ct), ct));

    [HttpPost("preview")]
    public async Task<ActionResult<CartPreviewDto>> Preview(CancellationToken ct)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var result = await cart.PreviewAsync(profileId, ct);
        return result.Ok ? Ok(result.Value) : Error(result.Status, result.Code!, result.Message!);
    }

    [HttpPost("checkout")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<CheckoutResultDto>> Checkout(CheckoutDto dto, CancellationToken ct,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey)
    {
        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var outcome = await idempotency.BeginAsync(CurrentUserId, "cart-checkout", idempotencyKey,
            IdempotencyService.HashPayload(dto), ct);
        if (outcome.IsReplay) return IdempotencyService.ReplayResult(outcome.ReplayStatus!.Value, outcome.ReplayBody!);
        if (outcome.TooLong) return Error(400, "IDEMPOTENCY_KEY_TOO_LONG", "کلید Idempotency بیش از حد طولانی است");
        if (outcome.Conflict) return Error(409, "IDEMPOTENCY_KEY_CONFLICT", "این کلید Idempotency قبلاً با دادهٔ متفاوت استفاده شده است");

        var result = await cart.CheckoutAsync(CurrentUserId, profileId, dto, ct);
        if (!result.Ok) return Error(result.Status, result.Code!, result.Message!);
        if (outcome.Claim is not null)
            await idempotency.CompleteAsync(outcome.Claim, StatusCodes.Status201Created, result.Value, ct);
        return StatusCode(StatusCodes.Status201Created, result.Value);
    }
}
