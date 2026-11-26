using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

public class CourtBooking : BaseEntity
{
    public int CourtTimeSlotId { get; set; }
    public CourtTimeSlot CourtTimeSlot { get; set; } = null!;

    public int? MatchId { get; set; }
    public Match? Match { get; set; }

    public int BookerPlayerProfileId { get; set; }
    public PlayerProfile BookerPlayerProfile { get; set; } = null!;

    public decimal TotalPrice { get; set; }
    public decimal MinimumRequiredPayment { get; set; }
    public decimal PaidAmount { get; set; }

    public BookingPaymentMode PaymentMode { get; set; }
    public CourtBookingStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? ConfirmedAt { get; set; }

    public List<BookingParticipant> Participants { get; set; } = new();
}