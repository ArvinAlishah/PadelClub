using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities;

public class Court : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string? Description { get; set; }

    public decimal HourlyRate { get; set; }

    public List<string> Features { get; set; } = new();


    public double AverageRating { get; set; }
    public int RatingCount { get; set; }

    public List<CourtImage> Images { get; set; } = new();

    public decimal MinimumBookingPayment { get; set; }

    public List<CourtTimeSlot> TimeSlots { get; set; } = new();

    public List<CourtReview> Reviews { get; set; } = new();
}