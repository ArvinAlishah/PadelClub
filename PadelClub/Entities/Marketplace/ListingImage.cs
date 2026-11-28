using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// تصاویر آگهی
public class ListingImage : BaseEntity
{
    public int ListingId { get; set; }
    public Listing Listing { get; set; } = null!;

    public string ImageUrl { get; set; } = null!;
    public bool IsMain { get; set; }
    public int DisplayOrder { get; set; }
}
