namespace PadelClub.Entities;

public class Club : BaseEntity
{
    public int RentalOwnerProfileId { get; set; }
    public RentalOwnerProfile RentalOwnerProfile { get; set; } = null!;

    public string Name { get; set; } = null!;

    // چرخه تأیید: Draft -> PendingReview -> Approved / Rejected / Suspended / Archived
    public ClubStatus Status { get; set; } = ClubStatus.Draft;

    public string? Description { get; set; }

    public int EstablishmentYear { get; set; }

    public int CityId { get; set; }
    public City City { get; set; } = null!;

    public string? Address { get; set; }

    public string? PhoneNumber { get; set; }

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    public double AverageRating { get; set; }
    public int RatingCount { get; set; }

    // باشگاه‌های ویژه در صفحه اصلی اول نمایش داده می‌شوند (توسط ادمین)
    public bool IsFeatured { get; set; }

    public List<Court> Courts { get; set; } = new();
    public List<ClubImage> Images { get; set; } = new();
    public List<ClubReview> Reviews { get; set; } = new();
}