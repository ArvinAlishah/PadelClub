using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// سیاست لغو پلکانی باشگاه
public class CancellationPolicy : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public string Name { get; set; } = null!;
    public bool IsDefault { get; set; }

    public List<CancellationPolicyTier> Tiers { get; set; } = new();
}
