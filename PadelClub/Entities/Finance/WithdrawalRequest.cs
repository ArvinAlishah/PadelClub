using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// درخواست برداشت از کیف پول به شبا
public class WithdrawalRequest : BaseEntity
{
    public int WalletId { get; set; }
    public Wallet Wallet { get; set; } = null!;

    public decimal Amount { get; set; }
    public decimal FeeAmount { get; set; }

    public string Iban { get; set; } = null!;

    public WithdrawalStatus Status { get; set; }
    public string? RejectionReason { get; set; }

    public int? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }

    public string? TrackingCode { get; set; }
    public DateTime? PaidAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
