using PadelPlatform.Domain.Common;

namespace PadelClub.Entities.Identity
{
    // جدول مرجع نقش‌ها (Player, Coach, ClubOwner, Staff, Admin, SuperAdmin)
    // ارتباط نقش با کاربر فقط از طریق UserRoleEntity است
    public class Role : BaseEntity
    {
        public string DisplayName { get; set; } = null!;
    }
}
