using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// خدمات اضافه رزرو: اجاره راکت، توپ، مربی، نورپردازی
public class Extra : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public string Name { get; set; } = null!;
    public string? Description { get; set; }

    public ExtraPricingType PricingType { get; set; }
    public decimal Price { get; set; }
}
