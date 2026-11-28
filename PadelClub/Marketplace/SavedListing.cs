using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities;

// آگهی‌های ذخیره‌شده
public class SavedListing : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int ListingId { get; set; }
    public Listing Listing { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
}
