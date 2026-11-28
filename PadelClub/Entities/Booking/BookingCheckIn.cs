using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// ثبت چک‌این (QR یا کد یکتا)
public class BookingCheckIn : BaseEntity
{
    public int CourtBookingId { get; set; }
    public CourtBooking CourtBooking { get; set; } = null!;

    public CheckInMethod Method { get; set; }
    public int? CheckedInByUserId { get; set; }

    public DateTime CheckedInAt { get; set; }
}
