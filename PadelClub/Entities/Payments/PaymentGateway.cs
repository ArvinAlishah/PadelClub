namespace PadelClub.Entities;

// رجیستری درگاه‌های پرداخت؛ از config مقداردهی و در startup همگام می‌شود
public class PaymentGateway : BaseEntity
{
    public string Key { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public string AdapterKey { get; set; } = null!;

    public bool IsEnabled { get; set; }
    public bool IsDefault { get; set; }
    public int DisplayOrder { get; set; }

    public decimal MinAmount { get; set; }
    public decimal MaxAmount { get; set; }

    public DateTime CreatedAt { get; set; }
}
