using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// جابه‌جایی رزرو به اسلات دیگر
public class BookingReschedule : BaseEntity
{
    public int CourtBookingId { get; set; }
    public CourtBooking CourtBooking { get; set; } = null!;

    public int OldTimeSlotId { get; set; }
    public int NewTimeSlotId { get; set; }

    // مثبت = کاربر باید بپردازد، منفی = به کاربر برمی‌گردد
    public decimal PriceDifference { get; set; }

    public DateTime CreatedAt { get; set; }
}
