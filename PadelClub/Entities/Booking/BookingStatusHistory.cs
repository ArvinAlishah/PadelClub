using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// هر انتقال وضعیت رزرو ثبت می‌شود
public class BookingStatusHistory : BaseEntity
{
    public int CourtBookingId { get; set; }
    public CourtBooking CourtBooking { get; set; } = null!;

    public CourtBookingStatus? FromStatus { get; set; }
    public CourtBookingStatus ToStatus { get; set; }

    // خالی = سیستم (مثلا انقضای Hold)
    public int? ChangedByUserId { get; set; }
    public string? Reason { get; set; }

    public DateTime CreatedAt { get; set; }
}
