using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// آیتم سبد رزرو
public class CartItem : BaseEntity
{
    public int CartId { get; set; }
    public Cart Cart { get; set; } = null!;

    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;

    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }

    // قیمت لحظه افزودن؛ قیمت نهایی هنگام Hold دوباره محاسبه می‌شود
    public decimal QuotedPrice { get; set; }
}
