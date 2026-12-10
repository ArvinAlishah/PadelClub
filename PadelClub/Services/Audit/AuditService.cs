using System.Text.Json;
using PadelClub.Data;

namespace PadelClub.Services;

// ثبت اقدامات حساس (ادمین و مالی) در AuditLog؛
// فقط به ChangeTracker اضافه می‌کند و ذخیره را به SaveChanges خودِ اقدام می‌سپارد
// تا اقدام و لاگش در یک تراکنش باشند
public class AuditService(AppDbContext db, IHttpContextAccessor http, TimeProvider time)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public void Record(int? userId, string action, string entityType, object? entityId,
        object? oldValues = null, object? newValues = null)
    {
        var ctx = http.HttpContext;
        db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId?.ToString(),
            OldValuesJson = oldValues is null ? null : JsonSerializer.Serialize(oldValues, Json),
            NewValuesJson = newValues is null ? null : JsonSerializer.Serialize(newValues, Json),
            IpAddress = ctx?.Connection.RemoteIpAddress?.ToString(),
            RequestId = ctx?.TraceIdentifier,
            CreatedAt = time.GetUtcNow().UtcDateTime,
        });
    }
}
