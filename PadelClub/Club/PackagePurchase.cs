using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// خرید پکیج توسط بازیکن - هر جلسه یک رزرو مستقل با SeriesId مشترک
public class PackagePurchase : BaseEntity
{
    public int ClubPackageId { get; set; }
    public ClubPackage ClubPackage { get; set; } = null!;

    public int PlayerProfileId { get; set; }
    public PlayerProfile PlayerProfile { get; set; } = null!;

    public Guid SeriesId { get; set; }
    public int SessionsRemaining { get; set; }
    public decimal PaidAmount { get; set; }

    public PackagePurchaseStatus Status { get; set; }

    public DateTime PurchasedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
