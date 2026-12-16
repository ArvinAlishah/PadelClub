using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/feedback")]
[Authorize]
public class FeedbackController : ApiControllerBase
{
    private readonly TimeProvider _time;

    public FeedbackController(AppDbContext db, TimeProvider time) : base(db) => _time = time;

    [HttpPost]
    public async Task<IActionResult> Create(CreateFeedbackDto dto, CancellationToken ct)
    {
        if (dto.Type < (int)FeedbackType.Suggestion || dto.Type > (int)FeedbackType.Complaint)
            return Error(400, "INVALID_FEEDBACK_TYPE", "نوع بازخورد معتبر نیست");

        var subject = dto.Subject?.Trim() ?? "";
        var message = dto.Message?.Trim() ?? "";
        if (subject.Length == 0) return Error(400, "VALIDATION_ERROR", "موضوع بازخورد را وارد کنید");
        if (message.Length == 0) return Error(400, "VALIDATION_ERROR", "متن بازخورد را وارد کنید");
        if (subject.Length > 200) return Error(400, "VALIDATION_ERROR", "موضوع بیش از حد طولانی است");
        if (message.Length > 4000) return Error(400, "VALIDATION_ERROR", "متن بازخورد بیش از حد طولانی است");

        Db.Feedbacks.Add(new Feedback
        {
            UserId = CurrentUserId,
            Type = (FeedbackType)dto.Type,
            Status = FeedbackStatus.Pending,
            Subject = subject,
            Message = message,
            CreatedAt = _time.GetUtcNow().UtcDateTime
        });
        await Db.SaveChangesAsync(ct);
        return Ok(new { message = "بازخورد شما ثبت شد." });
    }

    [HttpGet("me")]
    public async Task<ActionResult<List<FeedbackDto>>> Mine(CancellationToken ct)
    {
        var uid = CurrentUserId;
        var rows = await Db.Feedbacks.AsNoTracking()
            .Where(f => f.UserId == uid && f.IsActive)
            .OrderByDescending(f => f.CreatedAt).ThenByDescending(f => f.Id)
            .ToListAsync(ct);

        return rows.Select(ToDto).ToList();
    }

    internal static FeedbackDto ToDto(Feedback f) => new(
        f.Id,
        (int)f.Type,
        FeedbackLabels.TypeName(f.Type),
        (int)f.Status,
        FeedbackLabels.StatusName(f.Status),
        f.Subject,
        f.Message,
        f.AdminResponse,
        f.CreatedAt,
        f.ResolvedAt);
}

[Route("api/admin/feedback")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminFeedbackController : ApiControllerBase
{
    private readonly TimeProvider _time;

    public AdminFeedbackController(AppDbContext db, TimeProvider time) : base(db) => _time = time;

    [HttpGet]
    public async Task<ActionResult<PagedResult<FeedbackDto>>> List(
        [FromQuery] int? status = null,
        [FromQuery] int? type = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = Db.Feedbacks.AsNoTracking().Where(f => f.IsActive);
        if (status is not null) query = query.Where(f => (int)f.Status == status);
        if (type is not null) query = query.Where(f => (int)f.Type == type);

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(f => f.CreatedAt).ThenByDescending(f => f.Id)
            .Skip((p - 1) * size).Take(size)
            .ToListAsync(ct);

        return new PagedResult<FeedbackDto>(rows.Select(FeedbackController.ToDto).ToList(), total, p, size);
    }

    [HttpPost("{id:int}/resolve")]
    public async Task<ActionResult<FeedbackDto>> Resolve(int id, ResolveFeedbackDto dto, CancellationToken ct)
    {
        var feedback = await Db.Feedbacks.FirstOrDefaultAsync(f => f.Id == id && f.IsActive, ct);
        if (feedback is null) return Error(404, "FEEDBACK_NOT_FOUND", "بازخورد پیدا نشد");

        if (dto.Status < (int)FeedbackStatus.InReview || dto.Status > (int)FeedbackStatus.Closed)
            return Error(400, "INVALID_STATUS", "وضعیت بازخورد معتبر نیست");

        var response = string.IsNullOrWhiteSpace(dto.Response) ? null : dto.Response.Trim();
        if (response is { Length: > 4000 })
            return Error(400, "VALIDATION_ERROR", "پاسخ بیش از حد طولانی است");

        var now = _time.GetUtcNow().UtcDateTime;
        var newStatus = (FeedbackStatus)dto.Status;
        var responseChanged = response is not null && response != feedback.AdminResponse;

        feedback.Status = newStatus;
        if (responseChanged)
        {
            feedback.AdminResponse = response;
            feedback.ResolvedByUserId = CurrentUserId;
            Notifier.Add(
                Db, feedback.UserId, NotificationType.Feedback,
                "پاسخ به بازخورد شما",
                response!,
                $"{{\"feedbackId\":{feedback.Id}}}");
        }

        feedback.ResolvedAt = newStatus is FeedbackStatus.Resolved or FeedbackStatus.Closed
            ? feedback.ResolvedAt ?? now
            : null;
        feedback.UpdatedAt = now;

        await Db.SaveChangesAsync(ct);
        return FeedbackController.ToDto(feedback);
    }
}
