using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Controllers;

[Route("api/notifications")]
[Authorize]
public class NotificationsController : ApiControllerBase
{
    private readonly TimeProvider _time;

    public NotificationsController(AppDbContext db, TimeProvider time) : base(db) => _time = time;

    [HttpGet]
    public async Task<ActionResult<PagedResult<NotificationDto>>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool unreadOnly = false,
        CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var uid = CurrentUserId;

        var query = Db.Notifications.AsNoTracking().Where(n => n.UserId == uid && n.IsActive);
        if (unreadOnly) query = query.Where(n => !n.IsRead);

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(n => new
            {
                n.Id, n.Type, n.Title, n.Body, n.DataJson,
                n.IsRead, n.ReadAt, n.SentAt, n.CreatedAt
            })
            .ToListAsync(ct);

        var items = rows
            .Select(n => new NotificationDto(
                n.Id, (int)n.Type, NotificationLabels.TypeName(n.Type), n.Title, n.Body, n.DataJson,
                n.IsRead, n.ReadAt, n.SentAt, n.CreatedAt))
            .ToList();

        return new PagedResult<NotificationDto>(items, total, p, size);
    }

    [HttpGet("preview")]
    public async Task<ActionResult<NotificationPreviewDto>> Preview(
        [FromQuery] int limit = 5,
        CancellationToken ct = default)
    {
        var uid = CurrentUserId;
        limit = Math.Clamp(limit, 1, 5);

        var query = Db.Notifications.AsNoTracking().Where(n => n.UserId == uid && n.IsActive);
        var unreadCount = await query.CountAsync(n => !n.IsRead, ct);
        var rows = await query
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Take(limit)
            .Select(n => new { n.Id, n.Type, n.Title, n.Body, n.DataJson, n.IsRead, n.CreatedAt })
            .ToListAsync(ct);

        var items = rows
            .Select(n => new NotificationPreviewItemDto(
                n.Id, (int)n.Type, NotificationLabels.TypeName(n.Type), n.Title,
                NotificationLabels.ShortMessage(n.Body), NotificationLabels.IconKey(n.Type),
                n.IsRead, NotificationLabels.TargetUrl(n.DataJson), n.CreatedAt))
            .ToList();

        return new NotificationPreviewDto(unreadCount, items);
    }

    [HttpGet("unread-count")]
    public async Task<ActionResult<UnreadCountDto>> UnreadCount(CancellationToken ct)
    {
        var uid = CurrentUserId;
        var count = await Db.Notifications.CountAsync(n => n.UserId == uid && n.IsActive && !n.IsRead, ct);
        return new UnreadCountDto(count);
    }

    [HttpPost("{id:int}/read")]
    [HttpPatch("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id, CancellationToken ct)
    {
        var uid = CurrentUserId;
        var notification = await Db.Notifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == uid && n.IsActive, ct);
        if (notification is null) return Error(404, "NOTIFICATION_NOT_FOUND", "اعلان پیدا نشد");

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = _time.GetUtcNow().UtcDateTime;
            await Db.SaveChangesAsync(ct);
        }
        return NoContent();
    }

    [HttpPost("read-all")]
    [HttpPost("mark-all-read")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        var uid = CurrentUserId;
        var unread = await Db.Notifications
            .Where(n => n.UserId == uid && n.IsActive && !n.IsRead)
            .ToListAsync(ct);
        if (unread.Count == 0) return NoContent();

        var now = _time.GetUtcNow().UtcDateTime;
        foreach (var n in unread)
        {
            n.IsRead = true;
            n.ReadAt = now;
        }
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("preferences")]
    public async Task<ActionResult<NotificationPreferencesDto>> GetPreferences(CancellationToken ct)
    {
        var uid = CurrentUserId;
        var pref = await Db.NotificationPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == uid, ct);
        return pref is null
            ? new NotificationPreferencesDto(true, true, null, null)
            : ToDto(pref);
    }

    [HttpPut("preferences")]
    public async Task<ActionResult<NotificationPreferencesDto>> UpdatePreferences(
        UpdateNotificationPreferencesDto dto, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(dto.QuietHoursStart) != string.IsNullOrWhiteSpace(dto.QuietHoursEnd))
            return Error(400, "INVALID_QUIET_HOURS", "ابتدا و انتهای ساعت سکوت را با هم وارد کنید");

        TimeSpan? start = null, end = null;
        if (!string.IsNullOrWhiteSpace(dto.QuietHoursStart))
        {
            if (!TimeOnly.TryParse(dto.QuietHoursStart, out var s) || !TimeOnly.TryParse(dto.QuietHoursEnd, out var e))
                return Error(400, "INVALID_QUIET_HOURS", "ساعت سکوت باید به شکل HH:mm باشد");
            start = s.ToTimeSpan();
            end = e.ToTimeSpan();
        }

        var uid = CurrentUserId;
        var pref = await Db.NotificationPreferences.FirstOrDefaultAsync(p => p.UserId == uid, ct);
        if (pref is null)
        {
            pref = new NotificationPreference { UserId = uid };
            Db.NotificationPreferences.Add(pref);
        }
        pref.PushEnabled = dto.PushEnabled;
        pref.EmailEnabled = dto.EmailEnabled;
        pref.QuietHoursStart = start;
        pref.QuietHoursEnd = end;
        await Db.SaveChangesAsync(ct);

        return ToDto(pref);
    }

    private static NotificationPreferencesDto ToDto(NotificationPreference pref) => new(
        pref.PushEnabled,
        pref.EmailEnabled,
        pref.QuietHoursStart?.ToString(@"hh\:mm"),
        pref.QuietHoursEnd?.ToString(@"hh\:mm"));
}
