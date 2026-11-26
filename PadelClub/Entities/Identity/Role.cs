using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities.Identity
{
    public class Role : BaseEntity
    {
        public string DisplayName { get; set; } = null!;

        public int UserId { get; set; }

        public User User { set; get; }
    }
}
