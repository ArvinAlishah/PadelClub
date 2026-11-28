using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities;

// کارکنان باشگاه (نقش Staff)
public class ClubStaff : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public ClubStaffPosition Position { get; set; }

    public DateTime CreatedAt { get; set; }
}
