using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// دفتر کل - فقط Append (ویرایش و حذف ممنوع)
public class LedgerEntry : BaseEntity
{
    public int WalletId { get; set; }
    public Wallet Wallet { get; set; } = null!;

    public LedgerEntryType Type { get; set; }
    public LedgerDirection Direction { get; set; }

    // همیشه مثبت؛ جهت با Direction مشخص می‌شود
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }

    // ارجاع به منبع، مثلا Booking / Refund / Withdrawal
    public string? ReferenceType { get; set; }
    public int? ReferenceId { get; set; }

    // جلوگیری از ثبت دوباره
    public string? IdempotencyKey { get; set; }

    public string? Description { get; set; }

    public DateTime CreatedAt { get; set; }
}
