namespace PadelClub.Entities;

public class Court : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public int SportId { get; set; } = 1;
    public Sport Sport { get; set; } = null!;
    public bool IsIndoor { get; set; }

    public string Name { get; set; } = null!;

    public string? Description { get; set; }

    public string? SurfaceType { get; set; }
    public bool HasLighting { get; set; }
    public string? RulesNotes { get; set; }

    public decimal HourlyRate { get; set; }

    public List<string> Features { get; set; } = new();

    public decimal MinimumBookingPayment { get; set; }

    public double AverageRating { get; set; }
    public int RatingCount { get; set; }

    public bool IsFeatured { get; set; }

    public List<CourtImage> Images { get; set; } = new();

    public List<CourtTimeSlot> TimeSlots { get; set; } = new();

    public List<CourtReview> Reviews { get; set; } = new();
}