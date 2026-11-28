using PadelClub.Enums;
using PadelPlatform.Domain.Common;

public class Payment : BaseEntity
{
    public int BookingParticipantId { get; set; }
    public BookingParticipant BookingParticipant { get; set; } = null!;

    public decimal Amount { get; set; }

    public string? Gateway { get; set; }
    public string? Authority { get; set; }
    public string? TrackingCode { get; set; }

    public PaymentStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
}