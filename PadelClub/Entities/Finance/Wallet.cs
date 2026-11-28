using System.ComponentModel.DataAnnotations;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities;

// کیف پول داخلی (یک به یک با User)
public class Wallet : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    // تومان. هرگز مستقیم تغییر نکند؛ فقط از طریق LedgerEntry
    public decimal Balance { get; set; }

    // مبلغ رزرو شده برای درخواست‌های برداشت در انتظار
    public decimal LockedBalance { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public List<LedgerEntry> LedgerEntries { get; set; } = new();
}
