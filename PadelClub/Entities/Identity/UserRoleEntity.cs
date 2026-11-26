using PadelClub.Entities.Identity;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Enums;

namespace PadelPlatform.Domain.Entities.Identity;


public class UserRoleEntity : BaseEntity
{
    public long UserId { get; set; }

    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;
}
