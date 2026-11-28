using PadelClub.Entities.Identity;
using PadelPlatform.Domain.Common;

namespace PadelPlatform.Domain.Entities.Identity;

public class UserRoleEntity : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;
}
