using PadelClub.Entities.Address;
using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities;

// آگهی فروش زمین، باشگاه یا سهم
public class Listing : BaseEntity
{
    public int SellerUserId { get; set; }
    public User SellerUser { get; set; } = null!;

    public ListingType Type { get; set; }
    public ListingStatus Status { get; set; }

    public string Title { get; set; } = null!;
    public string? Description { get; set; }

    public decimal Price { get; set; }
    public bool IsNegotiable { get; set; } = true;

    public int CityId { get; set; }
    public City City { get; set; } = null!;
    public string? Address { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    public decimal? AreaSquareMeters { get; set; }
    public int? CourtsCount { get; set; }

    // برای club_share
    public decimal? SharePercent { get; set; }

    public string? RejectionReason { get; set; }
    public int? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }

    public int ViewCount { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }

    public List<ListingImage> Images { get; set; } = new();
    public List<Offer> Offers { get; set; } = new();
    public List<VisitRequest> VisitRequests { get; set; } = new();
    public List<Inquiry> Inquiries { get; set; } = new();
}
