using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// بازپرداخت
public class Refund : BaseEntity
{
    public int CourtBookingId { get; set; }
    public CourtBooking CourtBooking { get; set; } = null!;

    public int? BookingParticipantId { get; set; }
    public int? PaymentId { get; set; }

    public decimal Amount { get; set; }

    // درصد اعمال‌شده از سیاست لغو Snapshot
    public decimal RefundPercent { get; set; }

    public RefundReason Reason { get; set; }
    public RefundDestination Destination { get; set; }
    public RefundStatus Status { get; set; }

    public int? LedgerEntryId { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
}
