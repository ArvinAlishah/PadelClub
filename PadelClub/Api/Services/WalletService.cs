using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Services;

public static class Notifier
{
    // فقط اعلان درون‌برنامه را ثبت می‌کند؛ ارسال Push/ایمیل با Worker جدا انجام می‌شود
    public static void Add(AppDbContext db, int userId, NotificationType type, string title, string body, string? dataJson = null)
        => db.Notifications.Add(new Notification
        {
            UserId = userId, Type = type, Title = title, Body = body, DataJson = dataJson,
            Channels = NotificationChannel.InApp | NotificationChannel.Push,
            IsTransactional = true, CreatedAt = DateTime.UtcNow
        });
}

// تغییر موجودی فقط از این سرویس و همراه با ردیف Ledger انجام می‌شود
// متدها ذخیره نمی‌کنند؛ فراخواننده همراه بقیه تغییرات SaveChanges می‌زند تا همه اتمیک باشد
public class WalletService
{
    private readonly AppDbContext _db;
    public WalletService(AppDbContext db) => _db = db;

    public async Task<Wallet> GetOrCreateAsync(int userId, CancellationToken ct)
    {
        var wallet = await _db.Wallets.FirstOrDefaultAsync(w => w.UserId == userId, ct);
        if (wallet is not null) return wallet;

        wallet = new Wallet { UserId = userId, CreatedAt = DateTime.UtcNow };
        _db.Wallets.Add(wallet);
        await _db.SaveChangesAsync(ct);
        return wallet;
    }

    public async Task<bool> KeyExistsAsync(string key, CancellationToken ct)
        => await _db.LedgerEntries.AnyAsync(l => l.IdempotencyKey == key, ct);

    public void Credit(Wallet wallet, decimal amount, LedgerEntryType type, string? refType, int? refId, string? key, string? description)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        wallet.Balance += amount;
        AddEntry(wallet, LedgerDirection.Credit, amount, type, refType, refId, key, description);
    }

    // اگر موجودی کافی نباشد false برمی‌گرداند و چیزی تغییر نمی‌کند
    public bool TryDebit(Wallet wallet, decimal amount, LedgerEntryType type, string? refType, int? refId, string? key, string? description)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (wallet.Balance < amount) return false;
        wallet.Balance -= amount;
        AddEntry(wallet, LedgerDirection.Debit, amount, type, refType, refId, key, description);
        return true;
    }

    // اعتبار با کلید یکتا؛ اگر قبلاً ثبت شده باشد دوباره اعمال نمی‌شود (Idempotent)
    public async Task<bool> CreditOnceAsync(Wallet wallet, decimal amount, LedgerEntryType type, string refType, int refId, string key, string? description, CancellationToken ct)
    {
        if (await KeyExistsAsync(key, ct)) return false;
        Credit(wallet, amount, type, refType, refId, key, description);
        return true;
    }

    private void AddEntry(Wallet wallet, LedgerDirection dir, decimal amount, LedgerEntryType type, string? refType, int? refId, string? key, string? description)
        => _db.LedgerEntries.Add(new LedgerEntry
        {
            WalletId = wallet.Id, Type = type, Direction = dir, Amount = amount, BalanceAfter = wallet.Balance,
            ReferenceType = refType, ReferenceId = refId, IdempotencyKey = key, Description = description,
            CreatedAt = DateTime.UtcNow
        });

    // پس از تأیید پرداخت درگاه شارژ می‌شود
    public async Task SettleTopUpAsync(WalletTopUp topUp, string? trackingCode, CancellationToken ct)
    {
        if (topUp.Status != TopUpStatus.Pending) return;

        var wallet = await _db.Wallets.FirstAsync(w => w.Id == topUp.WalletId, ct);
        var credited = await CreditOnceAsync(wallet, topUp.Amount, LedgerEntryType.TopUp, "WalletTopUp", topUp.Id,
            $"topup:{topUp.Id}", "شارژ کیف پول", ct);
        if (!credited) return;

        topUp.Status = TopUpStatus.Successful;
        topUp.TrackingCode = trackingCode;
        topUp.PaidAt = DateTime.UtcNow;
        Notifier.Add(_db, wallet.UserId, NotificationType.System, "شارژ کیف پول", $"کیف پول شما {topUp.Amount:N0} تومان شارژ شد");
    }
}
