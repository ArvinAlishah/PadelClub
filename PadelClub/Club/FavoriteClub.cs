using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// باشگاه‌های مورد علاقه بازیکن
public class FavoriteClub : BaseEntity
{
    public int PlayerProfileId { get; set; }
    public PlayerProfile PlayerProfile { get; set; } = null!;

    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
}
