using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// تگ امکانات که مالک اضافه می‌کند و در جستجو استفاده می‌شود
public class ClubTag : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public string Name { get; set; } = null!;
}
