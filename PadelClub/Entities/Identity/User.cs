using PadelClub.Entities.Address;
using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities;

namespace PadelPlatform.Domain.Entities.Identity;

public class User : BaseEntity
{
    public string Mobile { get; set; } = null!;

    public string Name { get; set; } = null!;
    public string LastName { get; set; } = null!;
    public string? Email { get; set; }
    public string PasswordHash { get; set; } = null!;          
    public bool IsActive { get; set; }

    public GenderEnum  Gender{ set; get; }

    public DateTime? LastLoginAt { get; set; }

    public int CityId { set; get; }

    public City City { set; get; } = null!;

    public int ProvinceId { set; get; }

    public Province Province { set; get; } = null!;

    public ICollection<UserRoleEntity> UserRoles { get; set; } = new List<UserRoleEntity>();

 
}
