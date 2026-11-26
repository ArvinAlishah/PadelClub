using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

public class BookingParticipant : BaseEntity
{
    public int CourtBookingId { get; set; }
    public CourtBooking CourtBooking { get; set; } = null!;

    public int PlayerProfileId { get; set; }
    public PlayerProfile PlayerProfile { get; set; } = null!;

    public decimal ShareAmount { get; set; }
    public decimal PaidAmount { get; set; }

    public BookingParticipantStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
}