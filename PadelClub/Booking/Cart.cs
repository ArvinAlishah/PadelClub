using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// سبد رزرو موقت - اسلات را قفل نمی‌کند
public class Cart : BaseEntity
{
    public int PlayerProfileId { get; set; }
    public PlayerProfile PlayerProfile { get; set; } = null!;

    public CartStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }

    public List<CartItem> Items { get; set; } = new();
}
