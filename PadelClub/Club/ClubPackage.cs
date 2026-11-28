using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// پکیج جلسات پیش‌پرداخت
public class ClubPackage : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public string Name { get; set; } = null!;
    public int SessionCount { get; set; }
    public decimal TotalPrice { get; set; }
    public int ValidityDays { get; set; }
}
