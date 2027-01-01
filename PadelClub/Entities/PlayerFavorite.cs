namespace PadelClub.Entities;

// علاقه‌مندی‌های بازیکن؛ در هر ردیف فقط یکی از ClubId یا CourtId مقدار دارد
// (محدودیت یکتای فیلترشده جلوی تکرار همان باشگاه/زمین برای یک کاربر را می‌گیرد)
public class PlayerFavorite : BaseEntity
{
    public int PlayerProfileId { get; set; }
    public PlayerProfile PlayerProfile { get; set; } = null!;

    public int? ClubId { get; set; }
    public Club? Club { get; set; }

    public int? CourtId { get; set; }
    public Court? Court { get; set; }

    public DateTime CreatedAt { get; set; }
}
