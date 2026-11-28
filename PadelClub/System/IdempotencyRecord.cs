using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// کلید Idempotency برای درخواست‌های مالی
public class IdempotencyRecord : BaseEntity
{
    public string Key { get; set; } = null!;
    public int? UserId { get; set; }

    public string RequestHash { get; set; } = null!;
    public int? ResponseStatusCode { get; set; }
    public string? ResponseBody { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
