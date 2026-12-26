using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Controllers;

public sealed class KycSubmitDto
{
    [Required, MaxLength(200)] public string FullName { get; set; } = null!;
    [Required, RegularExpression(@"^\d{10}$")] public string NationalCode { get; set; } = null!;
    [Required, RegularExpression(@"^IR\d{24}$")] public string Iban { get; set; } = null!;
}
public sealed class KycRejectDto { [Required, MaxLength(1000)] public string Reason { get; set; } = null!; }
public record KycViewDto(int Id, int UserId, KycStatus Status, string? FullName, string? NationalCode, string? Iban, string? RejectionReason, DateTime SubmittedAt);

[Route("api")]
public class KycController : ApiControllerBase
{
    public KycController(AppDbContext db) : base(db) { }

    private static IQueryable<KycViewDto> View(IQueryable<KycDocument> q) => q.Select(k => new KycViewDto(
        k.Id, k.UserId, k.Status, k.FullName, k.NationalCode, k.Iban, k.RejectionReason, k.SubmittedAt));

    [HttpGet("kyc/me")]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        var uid = CurrentUserId;
        return Ok(new { current = await View(Db.KycDocuments.Where(k => k.UserId == uid).OrderByDescending(k => k.Id)).FirstOrDefaultAsync(ct) });
    }

    [HttpPost("kyc")]
    public async Task<IActionResult> Submit(KycSubmitDto dto, CancellationToken ct)
    {
        var uid = CurrentUserId;
        if (await Db.KycDocuments.AnyAsync(k => k.UserId == uid && k.Status != KycStatus.Rejected, ct))
            return Error(409, "KYC_EXISTS", "درخواست احراز هویت شما قبلاً ثبت شده است");
        Db.KycDocuments.Add(new KycDocument
        {
            UserId = uid, Type = KycType.Individual, Status = KycStatus.Pending, FullName = dto.FullName.Trim(),
            NationalCode = dto.NationalCode, Iban = dto.Iban, SubmittedAt = DateTime.UtcNow
        });
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("admin/kyc"), Authorize(Policy = Policies.AdminOnly)]
    public Task<List<KycViewDto>> Pending(CancellationToken ct)
        => View(Db.KycDocuments.Where(k => k.Status == KycStatus.Pending).OrderBy(k => k.Id)).ToListAsync(ct);

    [HttpPost("admin/kyc/{id:int}/approve"), Authorize(Policy = Policies.AdminOnly)]
    public Task<IActionResult> Approve(int id, CancellationToken ct) => Review(id, KycStatus.Approved, null, ct);

    [HttpPost("admin/kyc/{id:int}/reject"), Authorize(Policy = Policies.AdminOnly)]
    public Task<IActionResult> Reject(int id, KycRejectDto dto, CancellationToken ct) => Review(id, KycStatus.Rejected, dto.Reason, ct);

    private async Task<IActionResult> Review(int id, KycStatus status, string? reason, CancellationToken ct)
    {
        var k = await Db.KycDocuments.FirstOrDefaultAsync(x => x.Id == id && x.Status == KycStatus.Pending, ct);
        if (k is null) return NotFound();
        k.Status = status; k.RejectionReason = reason; k.ReviewedAt = DateTime.UtcNow; k.ReviewedByUserId = CurrentUserId;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }
}
