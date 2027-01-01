namespace PadelClub.Entities;

public class OrderCourtSlot : BaseEntity
{
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;

    public int CourtBookingId { get; set; }
    public CourtBooking CourtBooking { get; set; } = null!;

    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public decimal Price { get; set; }
}
