using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// لاگ حسابرسی اقدامات حساس - فقط Append
public class AuditLog : BaseEntity
{
    public int? UserId { get; set; }

    public string Action { get; set; } = null!;
    public string EntityType { get; set; } = null!;
    public string? EntityId { get; set; }

    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }

    public string? IpAddress { get; set; }
    public string? RequestId { get; set; }

    public DateTime CreatedAt { get; set; }
}
