using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Entities;

namespace PadelClub.Services;

// پشتیبانی از هدر Idempotency-Key برای درخواست‌های مالی؛ جدول IdempotencyRecords (موجود) بازاستفاده می‌شود.
// کلیدها namespace می‌شوند: «endpoint:u{userId}:{clientKey}» تا کاربران کلید یکدیگر را نبینند.
public sealed class IdempotencyResult
{
    public IdempotencyRecord? Claim { get; init; }
    public int? ReplayStatus { get; init; }
    public string? ReplayBody { get; init; }
    public bool Conflict { get; init; }
    public bool TooLong { get; init; }
    public bool IsReplay => ReplayStatus is not null;

    public static IdempotencyResult None { get; } = new();
    public static IdempotencyResult Conflicting() => new() { Conflict = true };
    public static IdempotencyResult TooLongKey() => new() { TooLong = true };
    public static IdempotencyResult Replayed(int status, string body) => new() { ReplayStatus = status, ReplayBody = body };
}

public class IdempotencyService(AppDbContext db)
{
    private static readonly TimeSpan RecordTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan InProgressStale = TimeSpan.FromMinutes(5);

    public static string HashPayload(object payload)
        => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));

    public static ContentResult ReplayResult(int status, string body) => new()
    {
        StatusCode = status,
        Content = body,
        ContentType = "application/json"
    };

    public async Task<IdempotencyResult> BeginAsync(int userId, string endpoint, string? clientKey,
        string requestHash, CancellationToken ct)
    {
        // هدر اختیاری است؛ بدون کلید رفتار قبلی حفظ می‌شود
        if (string.IsNullOrWhiteSpace(clientKey)) return IdempotencyResult.None;
        clientKey = clientKey.Trim();
        if (clientKey.Length > 100) return IdempotencyResult.TooLongKey();

        var key = $"{endpoint}:u{userId}:{clientKey}";
        var now = DateTime.UtcNow;
        var existing = await db.IdempotencyRecords.FirstOrDefaultAsync(r => r.Key == key, ct);

        if (existing is not null && existing.ExpiresAt > now)
        {
            if (existing.RequestHash != requestHash)
                return IdempotencyResult.Conflicting();
            if (existing.ResponseStatusCode is int status)
                return IdempotencyResult.Replayed(status, existing.ResponseBody!);
            // درخواست همزمان در جریان است؛ تا تکمیل یا کهنگی رکورد، 409 برمی‌گردد
            return IdempotencyResult.Conflicting();
        }

        if (existing is not null)
        {
            // رکورد منقضی یا نیمه‌کارهٔ کهنه؛ همان رکورد برای تلاش جدید بازیافت می‌شود
            existing.RequestHash = requestHash;
            existing.ResponseStatusCode = null;
            existing.ResponseBody = null;
            existing.CreatedAt = now;
            existing.ExpiresAt = now.Add(RecordTtl);
        }
        else
        {
            db.IdempotencyRecords.Add(new IdempotencyRecord
            {
                Key = key,
                UserId = userId,
                RequestHash = requestHash,
                CreatedAt = now,
                ExpiresAt = now.Add(RecordTtl)
            });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // رقابت همزمان روی شاخص یکتا
            return IdempotencyResult.Conflicting();
        }

        return new IdempotencyResult { Claim = await db.IdempotencyRecords.FirstAsync(r => r.Key == key, ct) };
    }

    public async Task CompleteAsync(IdempotencyRecord record, int statusCode, object body, CancellationToken ct)
    {
        record.ResponseStatusCode = statusCode;
        record.ResponseBody = JsonSerializer.Serialize(body);
        await db.SaveChangesAsync(ct);
    }
}
