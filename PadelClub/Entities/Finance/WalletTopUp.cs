using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// شارژ کیف پول از درگاه
public class WalletTopUp : BaseEntity
{
    public int WalletId { get; set; }
    public Wallet Wallet { get; set; } = null!;

    public decimal Amount { get; set; }

    public TopUpStatus Status { get; set; }

    public string? Gateway { get; set; }
    public string? Authority { get; set; }
    public string? TrackingCode { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
}
