using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;

namespace PadelClub.Controllers;

[Route("api/admin/matches")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.SuperAdmin}")]
public class AdminMatchesController : ApiControllerBase
{
    public record VoidResultDto(string? Reason);

    public AdminMatchesController(AppDbContext db) : base(db) { }

    [HttpPost("{matchId:int}/result/void")]
    public async Task<IActionResult> Void(int matchId, [FromBody] VoidResultDto? dto, CancellationToken ct)
    {
        var result = await Db.MatchResults.FirstOrDefaultAsync(r => r.MatchId == matchId, ct);
        if (result is null)
            return Error(404, "RESULT_NOT_FOUND", "نتیجه‌ای برای باطل کردن نیست");
        if (result.IsVoided)
            return Error(409, "ALREADY_VOIDED", "این نتیجه قبلاً باطل شده است");

        result.IsVoided = true;
        result.VoidReason = dto?.Reason;
        result.VoidedAt = DateTime.UtcNow;
        result.VoidedByUserId = CurrentUserId;

        Db.AuditLogs.Add(new AuditLog
        {
            UserId = CurrentUserId,
            Action = "AdminMatchResult.Void",
            EntityType = "MatchResult",
            EntityId = result.Id.ToString(),
            NewValuesJson = dto?.Reason,
            CreatedAt = DateTime.UtcNow,
        });

        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{matchId:int}/result/restore")]
    public async Task<IActionResult> Restore(int matchId, CancellationToken ct)
    {
        var result = await Db.MatchResults.FirstOrDefaultAsync(r => r.MatchId == matchId, ct);
        if (result is null)
            return Error(404, "RESULT_NOT_FOUND", "نتیجه‌ای برای بازیابی نیست");
        if (!result.IsVoided)
            return Error(409, "NOT_VOIDED", "این نتیجه باطل نشده است");

        result.IsVoided = false;
        result.VoidReason = null;
        result.VoidedAt = null;
        result.VoidedByUserId = null;

        Db.AuditLogs.Add(new AuditLog
        {
            UserId = CurrentUserId,
            Action = "AdminMatchResult.Restore",
            EntityType = "MatchResult",
            EntityId = result.Id.ToString(),
            CreatedAt = DateTime.UtcNow,
        });

        await Db.SaveChangesAsync(ct);
        return NoContent();
    }
}
