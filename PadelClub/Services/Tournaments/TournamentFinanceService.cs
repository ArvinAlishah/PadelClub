using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// ورودیه تیم‌ها: کسر از کیف پول ثبت‌نام‌کننده و بازپرداخت. ذخیره‌سازی با فراخواننده است تا همه اتمیک باشد
public class TournamentFinanceService(AppDbContext db, WalletService wallets)
{
    // false یعنی موجودی کافی نیست
    public async Task<bool> ChargeEntryAsync(TournamentTeam team, int userId, decimal amount, CancellationToken ct)
    {
        if (amount <= 0) return true;

        var wallet = await wallets.GetOrCreateAsync(userId, ct);
        if (!wallets.TryDebit(wallet, amount, LedgerEntryType.TournamentEntry, "TournamentTeam", team.Id,
                $"tournament-entry:{team.Id}", "ورودیه مسابقات")) return false;

        team.EntryFeePaid = amount;
        return true;
    }

    // درصدی از ورودیه پرداخت‌شده به کیف پول ثبت‌نام‌کننده برمی‌گردد (فقط یک بار به ازای هر تیم)
    public async Task RefundAsync(TournamentTeam team, decimal percent, CancellationToken ct)
    {
        var amount = decimal.Floor(team.EntryFeePaid * percent / 100m);
        if (amount <= 0) return;

        var userId = await db.PlayerProfiles.Where(p => p.Id == team.Player1ProfileId).Select(p => p.UserId).FirstAsync(ct);
        var wallet = await wallets.GetOrCreateAsync(userId, ct);
        var credited = await wallets.CreditOnceAsync(wallet, amount, LedgerEntryType.Refund, "TournamentTeam", team.Id,
            $"refund:tournament-team:{team.Id}", "بازپرداخت ورودیه مسابقات", ct);
        if (!credited) return;

        team.EntryFeePaid -= amount;
        Notifier.Add(db, userId, NotificationType.Refund, "بازپرداخت ورودیه", $"{amount:N0} تومان به کیف پول شما برگشت");
    }
}
