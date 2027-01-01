using PadelClub.Enums;

namespace PadelClub.Entities;

// رزرو موقت موجودی محصول برای سفارش در حال پرداخت درگاهی
public class InventoryReservation : BaseEntity
{
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int Quantity { get; set; }

    public InventoryReservationStatus Status { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
}
