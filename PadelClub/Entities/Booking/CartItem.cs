namespace PadelClub.Entities;

// آیتم سبد رزرو
public class CartItem : BaseEntity
{
    public int CartId { get; set; }
    public Cart Cart { get; set; } = null!;

    public int? CourtId { get; set; }
    public Court? Court { get; set; }

    public int? ProductId { get; set; }
    public Product? Product { get; set; }

    public int? ClubId { get; set; }

    public DateTime? StartTime { get; set; }
    public DateTime? EndTime { get; set; }

    public int Quantity { get; set; } = 1;

    // قیمت لحظه افزودن؛ قیمت نهایی هنگام Hold دوباره محاسبه می‌شود
    public decimal QuotedPrice { get; set; }
}
