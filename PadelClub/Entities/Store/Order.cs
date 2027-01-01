namespace PadelClub.Entities;

// سفارش فروشگاه
public class Order : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int? ClubId { get; set; }

    public decimal TotalAmount { get; set; }
    public OrderStatus Status { get; set; }

    public string? DeliveryAddress { get; set; }

    public string? Gateway { get; set; }
    public string? Authority { get; set; }
    public string? TrackingCode { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public List<OrderItem> Items { get; set; } = new();
    public List<OrderCourtSlot> CourtSlots { get; set; } = new();
}
