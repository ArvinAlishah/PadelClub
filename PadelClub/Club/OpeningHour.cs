using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// ساعات کاری هفتگی - در سطح باشگاه (CourtId خالی) یا زمین
public class OpeningHour : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public int? CourtId { get; set; }
    public Court? Court { get; set; }

    public DayOfWeek DayOfWeek { get; set; }
    public TimeSpan OpenTime { get; set; }
    public TimeSpan CloseTime { get; set; }
    public bool IsClosed { get; set; }
}
