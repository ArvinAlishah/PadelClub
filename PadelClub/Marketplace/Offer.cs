using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities;

// پیشنهاد قیمت خریدار
public class Offer : BaseEntity
{
    public int ListingId { get; set; }
    public Listing Listing { get; set; } = null!;

    public int BuyerUserId { get; set; }
    public User BuyerUser { get; set; } = null!;

    public decimal Amount { get; set; }
    public string? Message { get; set; }

    public OfferStatus Status { get; set; }
    public decimal? CounterAmount { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? RespondedAt { get; set; }
}
