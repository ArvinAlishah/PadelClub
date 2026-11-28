using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// Extra انتخاب‌شده در رزرو با قیمت Snapshot
public class BookingExtra : BaseEntity
{
    public int CourtBookingId { get; set; }
    public CourtBooking CourtBooking { get; set; } = null!;

    public int ExtraId { get; set; }
    public Extra Extra { get; set; } = null!;

    public int Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public decimal TotalPrice { get; set; }
}
