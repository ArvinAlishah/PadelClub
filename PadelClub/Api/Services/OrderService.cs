using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Services;

public class OrderService
{
    private readonly AppDbContext _db;
    private readonly WalletService _wallets;

    public OrderService(AppDbContext db, WalletService wallets) { _db = db; _wallets = wallets; }

    // بعد از پرداخت موفق: موجودی کسر می‌شود. اگر کالا تمام شده بود، کل مبلغ به کیف پول برمی‌گردد
    // کنترل همزمانی با RowVersion محصول است؛ دو خریدار همزمان نمی‌توانند موجودی را منفی کنند
    public async Task<bool> SettlePaidAsync(Order order, string? trackingCode, CancellationToken ct)
    {
        var items = await _db.OrderItems.Where(i => i.OrderId == order.Id).ToListAsync(ct);
        var productIds = items.Select(i => i.ProductId).ToList();
        var products = await _db.Products.Where(p => productIds.Contains(p.Id)).ToListAsync(ct);

        var enough = items.All(i => products.First(p => p.Id == i.ProductId).StockQuantity >= i.Quantity);
        if (enough)
        {
            foreach (var i in items) products.First(p => p.Id == i.ProductId).StockQuantity -= i.Quantity;
            order.Status = OrderStatus.Paid;
            order.PaidAt = DateTime.UtcNow;
            order.TrackingCode = trackingCode ?? PaymentService.NewTrackingCode();
            Notifier.Add(_db, order.UserId, NotificationType.Order, "پرداخت سفارش", $"سفارش #{order.Id} با موفقیت پرداخت شد");
        }
        else
        {
            await RefundToWalletAsync(order, "موجودی کالا کافی نبود", ct);
            order.Status = OrderStatus.Cancelled;
        }

        // تغییر همزمان موجودی DbUpdateConcurrencyException می‌دهد؛ کل تراکنش (از جمله کسر کیف پول) برگشت می‌خورد
        // و ConcurrencyExceptionFilter پاسخ 409 می‌دهد. دوباره Reload نمی‌کنیم چون کسر کیف پول از بین می‌رفت
        await _db.SaveChangesAsync(ct);
        return enough;
    }

    // بازگرداندن کامل مبلغ سفارش به کیف پول (Idempotent)
    public async Task RefundToWalletAsync(Order order, string description, CancellationToken ct)
    {
        var wallet = await _wallets.GetOrCreateAsync(order.UserId, ct);
        if (await _wallets.CreditOnceAsync(wallet, order.TotalAmount, LedgerEntryType.Refund, "Order", order.Id,
                $"refund:order:{order.Id}", description, ct))
            Notifier.Add(_db, order.UserId, NotificationType.Refund, "بازپرداخت", $"{order.TotalAmount:N0} تومان به کیف پول شما برگشت");
    }
}
