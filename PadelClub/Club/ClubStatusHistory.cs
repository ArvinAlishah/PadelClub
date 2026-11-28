using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// تاریخچه چرخه تأیید باشگاه
public class ClubStatusHistory : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public ClubStatus? FromStatus { get; set; }
    public ClubStatus ToStatus { get; set; }

    public int? ChangedByUserId { get; set; }
    public string? Reason { get; set; }

    public DateTime CreatedAt { get; set; }
}
