using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Services;

public class OrderService
{
    private readonly AppDbContext _db;
    private readonly WalletService _wallets;
    private readonly SlotService? _slots;
    private readonly PaymentOptions _expiry;

    public OrderService(AppDbContext db, WalletService wallets, SlotService? slots = null,
        Microsoft.Extensions.Options.IOptions<PaymentOptions>? expiry = null)
    {
        _db = db;
        _wallets = wallets;
        _slots = slots;
        _expiry = expiry?.Value ?? new PaymentOptions();
    }

    // بازبینی صفراعتماد قبل از کسر کیف پول یا شروع پرداخت درگاهی
    public async Task<ServiceResult<bool>> ValidateForPaymentAsync(Order order, CancellationToken ct)
    {
        var items = await _db.OrderItems.Include(i => i.Product).Where(i => i.OrderId == order.Id).ToListAsync(ct);
        foreach (var item in items)
        {
            if (item.Product is null || !item.Product.IsActive)
                return ServiceResult<bool>.Fail(409, "PRODUCT_UNAVAILABLE", "یکی از محصولات سفارش دیگر در دسترس نیست");
            if (item.Product.StockQuantity < item.Quantity)
                return ServiceResult<bool>.Fail(409, "OUT_OF_STOCK", $"موجودی محصول {item.Product.Name} کافی نیست");
            if (item.Product.Price != item.UnitPrice)
                return ServiceResult<bool>.Fail(409, "PRICE_CHANGED",
                    $"قیمت محصول {item.Product.Name} تغییر کرده است؛ لطفاً سبد خرید را دوباره بررسی کنید");
        }

        var courtSlots = await LoadCourtSlotsAsync(order.Id, ct);
        var now = DateTime.UtcNow;
        foreach (var slot in courtSlots)
        {
            var booking = slot.CourtBooking;
            var courtName = slot.Court?.Name ?? booking.CourtTimeSlot?.CourtId.ToString() ?? "";
            if (booking is null || booking.Status != CourtBookingStatus.PendingPayment || booking.HoldExpiresAt <= now)
                return ServiceResult<bool>.Fail(409, "SLOT_UNAVAILABLE", $"این زمان برای زمین {courtName} دیگر آزاد نیست");
            if (booking.CourtTimeSlot is null || booking.CourtTimeSlot.Status == CourtSlotStatus.Blocked)
                return ServiceResult<bool>.Fail(409, "SLOT_UNAVAILABLE", $"این زمان برای زمین {courtName} دیگر آزاد نیست");
            if (await HasOtherLiveBookingAsync(booking, now, ct))
                return ServiceResult<bool>.Fail(409, "SLOT_UNAVAILABLE", $"این زمان برای زمین {courtName} دیگر آزاد نیست");

            var slotStart = booking.CourtTimeSlot.StartTime;
            if (_slots is not null)
            {
                var court = await _slots.GetBookableCourtAsync(slot.CourtId, ct);
                if (court is null)
                    return ServiceResult<bool>.Fail(409, "SLOT_UNAVAILABLE", $"این زمان برای زمین {courtName} دیگر آزاد نیست");
                var (settings, tz) = await _slots.GetTimingAsync(slot.CourtId == court.Id ? slot.CourtId : slot.CourtId, ct);
                var localDate = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(slotStart, DateTimeKind.Utc), tz).Date;
                var daySlots = await _slots.GetSlotsAsync(court, settings, tz, localDate, ct);
                var live = daySlots.FirstOrDefault(s => SlotService.ToUtc(s.StartTime) == slotStart);
                if (live is null)
                    return ServiceResult<bool>.Fail(409, "SLOT_UNAVAILABLE", $"این زمان برای زمین {courtName} دیگر آزاد نیست");
                if (live.Price != slot.Price)
                    return ServiceResult<bool>.Fail(409, "PRICE_CHANGED",
                        $"قیمت زمین {courtName} تغییر کرده است؛ لطفاً سبد خرید را دوباره بررسی کنید");
            }
        }

        var expectedTotal = items.Sum(i => i.TotalPrice) + courtSlots.Sum(s => s.Price);
        if (order.TotalAmount != expectedTotal)
            return ServiceResult<bool>.Fail(409, "PRICE_CHANGED", "مبلغ سفارش تغییر کرده است؛ لطفاً سفارش را دوباره بررسی کنید");
        return ServiceResult<bool>.Success(true);
    }

    // تمدید مهلت Hold و رزرو موجودی هنگام آغاز پرداخت درگاهی تا فرصت کافی برای بازگشت از درگاه باشد
    // هر دو به یک مهلت مشترک تمدید می‌شوند تا سبد ترکیبی (زمین + محصول) هم‌زمان منقضی شود
    public async Task RefreshHoldsForGatewayAsync(Order order, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var hold = now.AddMinutes(BookingService.GatewayHoldCapMinutes);
        var courtSlots = await LoadCourtSlotsAsync(order.Id, ct);
        foreach (var slot in courtSlots)
            if (slot.CourtBooking.Status == CourtBookingStatus.PendingPayment)
                slot.CourtBooking.HoldExpiresAt = hold;

        // رزرو موجودی همان سفارش هم به همان مهلت تمدید می‌شود تا در سبد ترکیبی،
        // محصول زودتر از زمین آزاد نشود
        var reservations = await _db.InventoryReservations
            .Where(r => r.OrderId == order.Id && r.Status == InventoryReservationStatus.Active)
            .ToListAsync(ct);
        foreach (var reservation in reservations)
            reservation.ExpiresAt = now.AddMinutes(_expiry.InventoryReservationExpiryMinutes);
    }

    // آزادسازی Hold زمین‌ها هنگام لغو، شکست پرداخت یا بازپرداخت
    public async Task ReleaseCourtHoldsAsync(Order order, CourtBookingStatus status, CancellationToken ct)
    {
        var courtSlots = await LoadCourtSlotsAsync(order.Id, ct);
        var now = DateTime.UtcNow;
        foreach (var slot in courtSlots)
        {
            var booking = slot.CourtBooking;
            if (booking.Status is CourtBookingStatus.CancelledByUser or CourtBookingStatus.CancelledByAdmin
                or CourtBookingStatus.CancelledByClub or CourtBookingStatus.Expired) continue;
            if (booking.Status is CourtBookingStatus.PendingPayment or CourtBookingStatus.Confirmed)
            {
                var old = booking.Status;
                booking.Status = status;
                booking.HoldExpiresAt = now;
                foreach (var participant in booking.Participants)
                    participant.Status = BookingParticipantStatus.Cancelled;
                _db.BookingStatusHistories.Add(new BookingStatusHistory
                {
                    CourtBooking = booking, FromStatus = old, ToStatus = status, CreatedAt = now
                });
                var slotId = booking.CourtTimeSlotId;
                var occupiedByOther = await _db.CourtBookings.AnyAsync(b =>
                    b.Id != booking.Id && b.CourtTimeSlotId == slotId &&
                    ((b.Status == CourtBookingStatus.PendingPayment && b.HoldExpiresAt > now)
                     || b.Status == CourtBookingStatus.Confirmed || b.Status == CourtBookingStatus.CheckedIn
                     || b.Status == CourtBookingStatus.Completed), ct);
                if (!occupiedByOther && booking.CourtTimeSlot is not null)
                    booking.CourtTimeSlot.Status = CourtSlotStatus.Available;
            }
        }
    }

    // بعد از پرداخت موفق: موجودی کسر، رزروهای زمین تأیید و در صورت بروز تداخل مبلغ به کیف پول برگردانده می‌شود
    public async Task<bool> SettlePaidAsync(Order order, string? trackingCode, CancellationToken ct)
    {
        var items = await _db.OrderItems.Where(i => i.OrderId == order.Id).ToListAsync(ct);
        var productIds = items.Select(i => i.ProductId).ToList();
        var products = await _db.Products.Where(p => productIds.Contains(p.Id)).ToListAsync(ct);
        var courtSlots = await LoadCourtSlotsAsync(order.Id, ct);
        var now = DateTime.UtcNow;

        var enough = items.All(i => products.FirstOrDefault(p => p.Id == i.ProductId) is { IsActive: true } p
                                    && p.StockQuantity >= i.Quantity);
        var courtsAvailable = true;
        foreach (var slot in courtSlots)
        {
            var booking = slot.CourtBooking;
            if (booking.Status is CourtBookingStatus.CancelledByUser or CourtBookingStatus.CancelledByAdmin
                or CourtBookingStatus.CancelledByClub or CourtBookingStatus.Expired)
            {
                courtsAvailable = false;
                break;
            }
            if (booking.Status == CourtBookingStatus.PendingPayment)
            {
                if (booking.CourtTimeSlot is null || booking.CourtTimeSlot.Status == CourtSlotStatus.Blocked
                    || await HasOtherLiveBookingAsync(booking, now, ct))
                {
                    courtsAvailable = false;
                    break;
                }
            }
        }

        if (enough && courtsAvailable)
        {
            foreach (var i in items) products.First(p => p.Id == i.ProductId).StockQuantity -= i.Quantity;
            foreach (var slot in courtSlots)
            {
                var booking = slot.CourtBooking;
                if (booking.Status == CourtBookingStatus.PendingPayment)
                {
                    var old = booking.Status;
                    booking.Status = CourtBookingStatus.Confirmed;
                    booking.ConfirmedAt = now;
                    foreach (var participant in booking.Participants)
                        participant.Status = BookingParticipantStatus.Paid;
                    _db.BookingStatusHistories.Add(new BookingStatusHistory
                    {
                        CourtBooking = booking, FromStatus = old, ToStatus = CourtBookingStatus.Confirmed, CreatedAt = now
                    });
                }
                if (booking.CourtTimeSlot is not null)
                    booking.CourtTimeSlot.Status = CourtSlotStatus.Booked;
            }
            order.Status = OrderStatus.Paid;
            order.PaidAt = now;
            order.TrackingCode = trackingCode ?? PaymentService.NewTrackingCode();
            Notifier.Add(_db, order.UserId, NotificationType.Order, "پرداخت سفارش", $"سفارش #{order.Id} با موفقیت پرداخت شد");
        }
        else
        {
            var reason = !enough ? "موجودی کالا کافی نبود" : "زمان انتخابی زمین دیگر آزاد نبود";
            await RefundToWalletAsync(order, reason, ct);
            order.Status = OrderStatus.Cancelled;
            await ReleaseCourtHoldsAsync(order, CourtBookingStatus.Expired, ct);
        }

        await _db.SaveChangesAsync(ct);
        return enough && courtsAvailable;
    }

    // بازگرداندن کامل مبلغ سفارش به کیف پول (Idempotent)
    public async Task RefundToWalletAsync(Order order, string description, CancellationToken ct)
    {
        var wallet = await _wallets.GetOrCreateAsync(order.UserId, ct);
        if (await _wallets.CreditOnceAsync(wallet, order.TotalAmount, LedgerEntryType.Refund, "Order", order.Id,
                $"refund:order:{order.Id}", description, ct))
            Notifier.Add(_db, order.UserId, NotificationType.Refund, "بازپرداخت", $"{order.TotalAmount:N0} تومان به کیف پول شما برگشت");
    }

    private async Task<List<OrderCourtSlot>> LoadCourtSlotsAsync(int orderId, CancellationToken ct)
        => await _db.OrderCourtSlots
            .Include(s => s.Court)
            .Include(s => s.CourtBooking).ThenInclude(b => b.Participants)
            .Include(s => s.CourtBooking).ThenInclude(b => b.CourtTimeSlot)
            .Where(s => s.OrderId == orderId).ToListAsync(ct);

    private async Task<bool> HasOtherLiveBookingAsync(CourtBooking booking, DateTime now, CancellationToken ct)
        => await _db.CourtBookings.AnyAsync(b =>
            b.Id != booking.Id && b.CourtTimeSlotId == booking.CourtTimeSlotId &&
            ((b.Status == CourtBookingStatus.PendingPayment && b.HoldExpiresAt > now)
             || b.Status == CourtBookingStatus.Confirmed || b.Status == CourtBookingStatus.CheckedIn
             || b.Status == CourtBookingStatus.Completed), ct);
}
