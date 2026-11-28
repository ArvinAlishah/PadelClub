using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// تعطیلی تاریخ خاص، ساعات ویژه یا بازه چندروزه
public class ClubClosure : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public int? CourtId { get; set; }
    public Court? Court { get; set; }

    public ClosureType Type { get; set; }

    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }

    // فقط برای ساعات ویژه
    public TimeSpan? OpenTime { get; set; }
    public TimeSpan? CloseTime { get; set; }

    public string? Reason { get; set; }
}
