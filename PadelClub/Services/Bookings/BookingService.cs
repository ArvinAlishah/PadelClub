using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
namespace PadelClub.Services;

public static class MatchMath
{
    // ظرفیت = سازنده + بازیکنان موردنیاز، حداکثر MaxPlayers
    public static int Capacity(Match m) => m.MaxPlayers < 1 + m.RequiredPlayersCount ? m.MaxPlayers : 1 + m.RequiredPlayersCount;

    // تقسیم مساوی: بقیه سهم کف‌شده می‌پردازند و باقی‌مانده رُند با سازنده است تا جمع دقیقاً برابر کل شود
    public static (decimal Creator, decimal Others) EqualShares(decimal total, int capacity)
    {
        var others = decimal.Floor(total / capacity);
        return (total - (capacity - 1) * others, others);
    }
}

public enum CancelActor { Booker, Club, Admin }

public class BookingService
{
    public const int HoldMinutes = 10;
    public const int GatewayHoldCapMinutes = 20;          // سقف زمانی Hold هنگام باز بودن درگاه
    public const int PendingPaymentActiveMinutes = PaymentReconciliationService.StaleMinutes;
    public const decimal DefaultCommissionPercent = 10m;  // اگر CommissionRule نبود
    public const int ClubCancelScore = -10;

    private static readonly List<TierDto> DefaultTiers = new() { new(48, 100), new(24, 75), new(6, 50), new(0, 0) };

    private readonly AppDbContext _db;
    private readonly SlotService _slots;
    private readonly WalletService _wallets;
    private readonly PaymentService _payments;
    private readonly TimeProvider _timeProvider;

    public BookingService(AppDbContext db, SlotService slots, WalletService wallets, PaymentService payments,
        TimeProvider? timeProvider = null)
    {
        _db = db; _slots = slots; _wallets = wallets; _payments = payments;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    // =====================================================================
    // ساخت Hold
    // =====================================================================
    // تفسیرهای ممکن از StartTime ورودی؛ هیچ زمانی خاموش به UTC تبدیل نمی‌شود:
    // مقدار دارای Z/offset قطعی است، مقدار بدون منطقه هم به‌عنوان UTC و هم به‌عنوان وقت محلی باشگاه بررسی می‌شود.
    private static IEnumerable<DateTime> StartCandidates(DateTime value, TimeZoneInfo tz)
    {
        if (value.Kind == DateTimeKind.Utc) { yield return value; yield break; }
        if (value.Kind == DateTimeKind.Local) { yield return value.ToUniversalTime(); yield break; }

        var asUtc = DateTime.SpecifyKind(value, DateTimeKind.Utc);
        yield return asUtc;

        var local = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        if (!tz.IsInvalidTime(local))
        {
            var asLocal = TimeZoneInfo.ConvertTimeToUtc(local, tz);
            if (asLocal != asUtc) yield return asLocal;
        }
    }

    // آیا این اسلات رزرو زنده دارد؟ Hold منقضی‌شده «زنده» نیست.
    public Task<bool> SlotIsOccupiedAsync(int slotId, DateTime now, CancellationToken ct)
        => _db.CourtBookings.AnyAsync(b => b.CourtTimeSlotId == slotId
            && (SlotService.LiveWhenConfirmed.Contains(b.Status)
                || (b.Status == CourtBookingStatus.PendingPayment && b.HoldExpiresAt > now)), ct);

    public async Task<ServiceResult<int>> CreateAsync(int profileId, BookingCreateDto dto, CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var court = await _slots.GetBookableCourtAsync(dto.CourtId, ct);
        if (court is null) return ServiceResult<int>.Fail(404, "COURT_NOT_FOUND", "زمین پیدا نشد");

        var (settings, tz) = await _slots.GetTimingAsync(court.ClubId, ct);

        // قرارداد API: StartTime از لیست اسلات‌ها می‌آید و UTC است.
        // بعضی کلاینت‌ها همان ساعت را بدون Z و به وقت محلی باشگاه می‌فرستند؛ هیچ‌کدام خاموش فرض نمی‌شود.
        // تفسیری که دقیقاً روی یک اسلات موجود بنشیند انتخاب می‌شود و تفسیر UTC اولویت دارد (سازگاری با کلاینت قدیمی).
        DateTime start = default;
        SlotDto? chosen = null;
        var candidates = StartCandidates(dto.StartTime, tz).ToList();
        var candidateDates = candidates.Select(c => TimeZoneInfo.ConvertTimeFromUtc(c, tz).Date).Distinct().ToList();
        var slotsByDate = await _slots.GetSlotsForDatesAsync(court, settings, tz, candidateDates, ct);
        foreach (var candidate in candidates)
        {
            var localDate = TimeZoneInfo.ConvertTimeFromUtc(candidate, tz).Date;
            if (!slotsByDate.TryGetValue(localDate, out var slots)) continue;
            var slotMatch = slots.FirstOrDefault(s => s.StartTime == candidate && s.Available);
            if (slotMatch is null) continue;
            start = candidate;
            chosen = slotMatch;
            break;
        }
        if (chosen is null) return ServiceResult<int>.Fail(409, "SLOT_UNAVAILABLE", "این زمان قابل رزرو نیست");

        // ----- مچ -----
        Match? match = null;
        if (dto.MatchId is int matchId)
        {
            match = await _db.Matches.Include(m => m.CourtBooking)
                .FirstOrDefaultAsync(m => m.Id == matchId && m.IsActive, ct);
            if (match is null) return ServiceResult<int>.Fail(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");
            if (match.CreatorPlayerProfileId != profileId)
                return ServiceResult<int>.Fail(403, "FORBIDDEN", "فقط سازنده مچ می‌تواند برایش زمین رزرو کند");
            if (match.CourtBooking is not null)
                return ServiceResult<int>.Fail(409, "MATCH_HAS_BOOKING", "برای این مچ قبلاً زمین رزرو شده است");
            if (match.Status is MatchStatus.Cancelled or MatchStatus.Completed or MatchStatus.Expired or MatchStatus.InProgress)
                return ServiceResult<int>.Fail(409, "MATCH_LOCKED", "این مچ دیگر قابل رزرو نیست");
        }
        if (dto.PaymentMode == BookingPaymentMode.SplitPayment)
        {
            if (match is null)
                return ServiceResult<int>.Fail(400, "SPLIT_NEEDS_MATCH", "پرداخت تقسیمی فقط برای رزروِ متصل به مچ ممکن است");
            if (match.CostSplitType == MatchCostSplitType.CreatorPays)
                return ServiceResult<int>.Fail(400, "SPLIT_CONFLICT", "این مچ را سازنده کامل می‌پردازد؛ از پرداخت کامل استفاده کنید");
        }

        // ----- Extras -----
        var players = match?.MaxPlayers ?? 4;
        var extraRows = new List<(Extra Extra, int Quantity, decimal Total)>();
        if (dto.Extras is { Count: > 0 })
        {
            var ids = dto.Extras.Select(e => e.ExtraId).Distinct().ToList();
            var found = await _db.Extras.Where(e => ids.Contains(e.Id) && e.ClubId == court.ClubId && e.IsActive).ToListAsync(ct);
            if (found.Count != ids.Count) return ServiceResult<int>.Fail(400, "INVALID_EXTRA", "یکی از خدمات اضافه معتبر نیست");
            foreach (var sel in dto.Extras)
            {
                var extra = found.First(e => e.Id == sel.ExtraId);
                var unit = extra.PricingType == ExtraPricingType.PerPerson ? extra.Price * players : extra.Price;
                extraRows.Add((extra, sel.Quantity, unit * sel.Quantity));
            }
        }

        // ----- قیمت، کمیسیون و سیاست لغو (Snapshot) -----
        var slotPrice = chosen.Price;
        var extrasTotal = extraRows.Sum(e => e.Total);
        var total = slotPrice + extrasTotal;

        var commissionPercent = await _db.CommissionRules
            .Where(r => r.IsActive && (r.ClubId == court.ClubId || r.ClubId == null)
                        && r.EffectiveFrom <= now && (r.EffectiveTo == null || r.EffectiveTo > now))
            .OrderByDescending(r => r.ClubId != null).ThenByDescending(r => r.EffectiveFrom)
            .Select(r => (decimal?)r.Percent).FirstOrDefaultAsync(ct) ?? DefaultCommissionPercent;

        var tiers = await _db.CancellationPolicies
            .Where(p => p.ClubId == court.ClubId && p.IsDefault && p.IsActive)
            .Select(p => p.Tiers.Select(t => new TierDto(t.MinHoursBeforeStart, t.RefundPercent)).ToList())
            .FirstOrDefaultAsync(ct);
        if (tiers is null || tiers.Count == 0) tiers = DefaultTiers;

        // ----- سهم سازنده و حداقل لازم برای تأیید -----
        decimal bookerShare = total, required = total;
        if (dto.PaymentMode == BookingPaymentMode.SplitPayment)
        {
            // تقسیم مساوی: سهم دقیق سازنده؛ دلخواه: سازنده فعلاً حداقل پیش‌پرداخت زمین را می‌دهد و سهمش بعد از تعیین سهم‌ها نهایی می‌شود
            bookerShare = match!.CostSplitType == MatchCostSplitType.Equal
                ? MatchMath.EqualShares(total, MatchMath.Capacity(match)).Creator
                : total;
            // تقسیم مساوی: رزرو با پرداخت کامل سهم سازنده تأیید می‌شود.
            // دلخواه: تا تعیین سهم‌ها، حداقل پیش‌پرداخت زمین (یا کل مبلغ اگر تعریف نشده) لازم است
            required = match.CostSplitType == MatchCostSplitType.Equal
                ? bookerShare
                : (court.MinimumBookingPayment > 0 ? Min(court.MinimumBookingPayment, total) : total);
        }

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        // ----- ردیف اسلات (یکتا روی CourtId + StartTime) -----
        var slot = await _db.CourtTimeSlots.FirstOrDefaultAsync(s => s.CourtId == court.Id && s.StartTime == start, ct);
        if (slot is null)
        {
            slot = new CourtTimeSlot { CourtId = court.Id, StartTime = start, EndTime = chosen.EndTime, Status = CourtSlotStatus.Booked };
            _db.CourtTimeSlots.Add(slot);
        }
        else
        {
            if (slot.Status == CourtSlotStatus.Blocked)
                return ServiceResult<int>.Fail(409, "SLOT_UNAVAILABLE", "این زمان قابل رزرو نیست");

            // فقط Holdهایی که واقعاً منقضی شده‌اند آزاد می‌شوند؛ Hold معتبر کاربر دیگر دست‌نخورده می‌ماند
            var stale = await _db.CourtBookings
                .Where(b => b.CourtTimeSlotId == slot.Id && b.Status == CourtBookingStatus.PendingPayment
                            && b.HoldExpiresAt <= now).ToListAsync(ct);
            foreach (var b in stale) await ExpireInternalAsync(b, ct);
            if (stale.Count > 0) await _db.SaveChangesAsync(ct);

            // بازبینی داخل تراکنش: تصاحب اسلاتی که رزرو زنده دارد مجاز نیست
            if (await SlotIsOccupiedAsync(slot.Id, now, ct))
                return ServiceResult<int>.Fail(409, "SLOT_UNAVAILABLE", "این زمان قابل رزرو نیست");

            slot.EndTime = chosen.EndTime;
            slot.Status = CourtSlotStatus.Booked;
        }

        var booking = new CourtBooking
        {
            CourtTimeSlot = slot, BookerPlayerProfileId = profileId, TotalPrice = total,
            MinimumRequiredPayment = required, PaymentMode = dto.PaymentMode,
            Status = CourtBookingStatus.PendingPayment, CreatedAt = now, HoldExpiresAt = now.AddMinutes(HoldMinutes),
        };
        booking.Participants.Add(new BookingParticipant
        {
            PlayerProfileId = profileId, ShareAmount = bookerShare, Status = BookingParticipantStatus.Pending, CreatedAt = now
        });
        _db.CourtBookings.Add(booking);

        _db.BookingPriceSnapshots.Add(new BookingPriceSnapshot
        {
            CourtBooking = booking, BasePrice = slotPrice, ExtrasTotal = extrasTotal,
            CommissionPercent = commissionPercent, CommissionAmount = decimal.Floor(total * commissionPercent / 100m),
            CancellationPolicyJson = JsonSerializer.Serialize(tiers), CreatedAt = now
        });
        foreach (var (extra, qty, rowTotal) in extraRows)
            _db.BookingExtras.Add(new BookingExtra { CourtBooking = booking, ExtraId = extra.Id, Quantity = qty, UnitPrice = rowTotal / qty, TotalPrice = rowTotal });

        _db.BookingStatusHistories.Add(new BookingStatusHistory
        {
            CourtBooking = booking, FromStatus = null, ToStatus = CourtBookingStatus.PendingPayment, CreatedAt = now
        });

        if (match is not null)
        {
            // محل و زمان مچ از رزرو تکمیل می‌شود تا در جستجوی بازی‌های باز فیلتر شود
            booking.Match = match;
            match.TotalCost = total;
            match.ClubId = court.ClubId;
            match.CityId = await _db.Clubs.Where(c => c.Id == court.ClubId).Select(c => (int?)c.CityId).FirstOrDefaultAsync(ct);
            match.PreferredStartAt = start;
            match.PreferredEndAt = chosen.EndTime;
        }

        try
        {
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            // کس دیگری همزمان همین اسلات (یا همین مچ) را گرفته است
            return ServiceResult<int>.Fail(409, "SLOT_UNAVAILABLE", "این زمان همین حالا توسط شخص دیگری رزرو شد");
        }
        return ServiceResult<int>.Success(booking.Id);
    }

    // ساخت Hold زمین برای سفارش ترکیبی سبد خرید؛ ذخیره نهایی با تراکنش فراخوان انجام می‌شود
    public async Task<ServiceResult<CourtBooking>> CreateOrderCourtHoldAsync(int profileId, int courtId,
        DateTime startUtc, DateTime? endUtc, decimal? expectedPrice, CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var court = await _slots.GetBookableCourtAsync(courtId, ct);
        if (court is null) return ServiceResult<CourtBooking>.Fail(404, "COURT_NOT_FOUND", "زمین پیدا نشد");

        var (settings, tz) = await _slots.GetTimingAsync(court.ClubId, ct);
        var localDate = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(startUtc, DateTimeKind.Utc), tz).Date;
        var byDate = await _slots.GetSlotsForDatesAsync(court, settings, tz, new[] { localDate }, ct);
        var daySlots = byDate.TryGetValue(localDate, out var list) ? list : new List<SlotDto>();
        var chosen = daySlots.FirstOrDefault(s => SlotService.ToUtc(s.StartTime) == startUtc);
        if (chosen is null || !chosen.Available)
            return ServiceResult<CourtBooking>.Fail(409, "SLOT_UNAVAILABLE", $"این زمان برای زمین {court.Name} دیگر آزاد نیست");
        if (expectedPrice.HasValue && chosen.Price != expectedPrice.Value)
            return ServiceResult<CourtBooking>.Fail(409, "PRICE_CHANGED", $"قیمت زمین {court.Name} تغییر کرده است؛ لطفاً سبد خرید را دوباره بررسی کنید");

        var start = SlotService.ToUtc(chosen.StartTime);
        var end = SlotService.ToUtc(chosen.EndTime);
        var slot = await _db.CourtTimeSlots.FirstOrDefaultAsync(s => s.CourtId == court.Id && s.StartTime == start, ct);
        if (slot is null)
        {
            slot = new CourtTimeSlot { CourtId = court.Id, StartTime = start, EndTime = end, Status = CourtSlotStatus.Booked };
            _db.CourtTimeSlots.Add(slot);
        }
        else
        {
            if (slot.Status == CourtSlotStatus.Blocked)
                return ServiceResult<CourtBooking>.Fail(409, "SLOT_UNAVAILABLE", $"این زمان برای زمین {court.Name} دیگر آزاد نیست");
            if (await SlotIsOccupiedAsync(slot.Id, now, ct))
                return ServiceResult<CourtBooking>.Fail(409, "SLOT_UNAVAILABLE", $"این زمان برای زمین {court.Name} دیگر آزاد نیست");
            slot.EndTime = end;
            slot.Status = CourtSlotStatus.Booked;
        }

        var commissionPercent = await _db.CommissionRules
            .Where(r => r.IsActive && (r.ClubId == court.ClubId || r.ClubId == null)
                        && r.EffectiveFrom <= now && (r.EffectiveTo == null || r.EffectiveTo > now))
            .OrderByDescending(r => r.ClubId != null).ThenByDescending(r => r.EffectiveFrom)
            .Select(r => (decimal?)r.Percent).FirstOrDefaultAsync(ct) ?? DefaultCommissionPercent;
        var tiers = await _db.CancellationPolicies
            .Where(p => p.ClubId == court.ClubId && p.IsDefault && p.IsActive)
            .Select(p => p.Tiers.Select(t => new TierDto(t.MinHoursBeforeStart, t.RefundPercent)).ToList())
            .FirstOrDefaultAsync(ct);
        if (tiers is null || tiers.Count == 0) tiers = DefaultTiers;

        var total = chosen.Price;
        var booking = new CourtBooking
        {
            CourtTimeSlot = slot, BookerPlayerProfileId = profileId, TotalPrice = total,
            MinimumRequiredPayment = court.MinimumBookingPayment > 0 ? Min(court.MinimumBookingPayment, total) : total,
            PaymentMode = BookingPaymentMode.FullPayment,
            Status = CourtBookingStatus.PendingPayment, CreatedAt = now,
            HoldExpiresAt = now.AddMinutes(GatewayHoldCapMinutes),
        };
        booking.Participants.Add(new BookingParticipant
        {
            PlayerProfileId = profileId, ShareAmount = total, Status = BookingParticipantStatus.Pending, CreatedAt = now
        });
        _db.CourtBookings.Add(booking);
        _db.BookingPriceSnapshots.Add(new BookingPriceSnapshot
        {
            CourtBooking = booking, BasePrice = total, ExtrasTotal = 0,
            CommissionPercent = commissionPercent, CommissionAmount = decimal.Floor(total * commissionPercent / 100m),
            CancellationPolicyJson = JsonSerializer.Serialize(tiers), CreatedAt = now
        });
        _db.BookingStatusHistories.Add(new BookingStatusHistory
        {
            CourtBooking = booking, FromStatus = null, ToStatus = CourtBookingStatus.PendingPayment, CreatedAt = now
        });
        return ServiceResult<CourtBooking>.Success(booking);
    }

    // =====================================================================
    // پرداخت سهم سازنده (یا کل مبلغ)
    // =====================================================================
    public async Task<ServiceResult<PayResultDto>> PayAsync(int userId, int profileId, int bookingId, PayDto dto, CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        int gatewayPaymentId;
        int? walletPaymentId = null;
        decimal walletPortion;
        decimal gatewayPortion;

        // تراکنش کوتاه اول: اعتبارسنجی، کسر کیف پول و ثبت پرداخت درگاه در وضعیت Pending
        await using (var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            var booking = await _db.CourtBookings.Include(b => b.Participants)
                .FirstOrDefaultAsync(b => b.Id == bookingId, ct);
            if (booking is null || booking.BookerPlayerProfileId != profileId)
                return ServiceResult<PayResultDto>.Fail(404, "BOOKING_NOT_FOUND", "رزرو پیدا نشد");

            if (booking.Status == CourtBookingStatus.PendingPayment && booking.HoldExpiresAt <= now)
            {
                await ExpireInternalAsync(booking, ct);
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return ServiceResult<PayResultDto>.Fail(409, "HOLD_EXPIRED", "مهلت پرداخت تمام شده است");
            }
            if (booking.Status is not (CourtBookingStatus.PendingPayment or CourtBookingStatus.Confirmed))
                return ServiceResult<PayResultDto>.Fail(409, "INVALID_STATE", "این رزرو قابل پرداخت نیست");

            var participant = booking.Participants.First(p => p.PlayerProfileId == profileId);
            var paid = await _db.Payments.Where(p => p.BookingParticipantId == participant.Id && p.Status == PaymentStatus.Successful)
                .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

            var remaining = participant.ShareAmount - paid;
            if (remaining <= 0) return ServiceResult<PayResultDto>.Fail(409, "ALREADY_PAID", "سهم شما کامل پرداخت شده است");

            var needed = booking.Status == CourtBookingStatus.PendingPayment ? Max(booking.MinimumRequiredPayment - paid, 0) : remaining;
            var amount = dto.Amount ?? (needed > 0 ? needed : remaining);
            if (amount <= 0 || amount > remaining)
                return ServiceResult<PayResultDto>.Fail(400, "INVALID_AMOUNT", "مبلغ معتبر نیست");

            // جلوگیری از ساخت چند پرداخت هم‌زمان درگاه برای یک شرکت‌کننده
            var pendingCutoff = now.AddMinutes(-PendingPaymentActiveMinutes);
            if (dto.Method != PaymentMethod.Wallet
                && await _db.Payments.AnyAsync(p => p.BookingParticipantId == participant.Id
                    && p.Status == PaymentStatus.Pending && p.CreatedAt > pendingCutoff, ct))
                return ServiceResult<PayResultDto>.Fail(409, "PAYMENT_IN_PROGRESS", "یک پرداخت درگاه فعال برای این سهم وجود دارد");

            var plan = await PlanChargeAsync(userId, amount, dto, ct);
            if (!plan.Ok) return ServiceResult<PayResultDto>.Fail(plan.Status, plan.Code!, plan.Message!);

            walletPortion = plan.Value!.Wallet;
            gatewayPortion = plan.Value!.Gateway;
            var paidNow = 0m;

            // بخش کیف پول: فوری و موفق
            if (walletPortion > 0)
            {
                var wallet = await _wallets.GetOrCreateAsync(userId, ct);
                if (!_wallets.TryDebit(wallet, walletPortion, LedgerEntryType.BookingPayment, "CourtBooking", booking.Id, null, "پرداخت رزرو"))
                    return ServiceResult<PayResultDto>.Fail(402, "INSUFFICIENT_BALANCE", "موجودی کیف پول کافی نیست");

                var walletPayment = new Payment
                {
                    BookingParticipantId = participant.Id, Amount = walletPortion, Gateway = "Wallet",
                    TrackingCode = PaymentService.NewTrackingCode(), Status = PaymentStatus.Successful, CreatedAt = now, PaidAt = now
                };
                _db.Payments.Add(walletPayment);
                paidNow = walletPortion;
                await _db.SaveChangesAsync(ct);
                walletPaymentId = walletPayment.Id;
            }

            // بدون درگاه: همه‌چیز همین‌جا نهایی می‌شود
            if (gatewayPortion <= 0)
            {
                if (paidNow > 0) ApplyParticipantPaid(booking, participant, paid + paidNow, userId, now);
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                var status = booking.Status == CourtBookingStatus.Confirmed ? "Confirmed" : "PartiallyPaid";
                return ServiceResult<PayResultDto>.Success(new PayResultDto(status, paidNow, 0m, null, null));
            }

            // بخش درگاه: ردیف Pending پیش از فراخوانی HTTP ذخیره می‌شود
            var payment = new Payment
            {
                BookingParticipantId = participant.Id, Amount = gatewayPortion, Gateway = _payments.GatewayName,
                Status = PaymentStatus.Pending, CreatedAt = now
            };
            _db.Payments.Add(payment);
            await _db.SaveChangesAsync(ct);
            gatewayPaymentId = payment.Id;

            await tx.CommitAsync(ct);
        }

        // فراخوانی درگاه بیرون از تراکنش Serializable
        var req = await _payments.RequestAsync(gatewayPortion, $"رزرو زمین #{bookingId}", ct);
        _db.ChangeTracker.Clear();

        // تراکنش کوتاه دوم: ثبت نتیجه درگاه با بررسی idempotency
        await using (var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            var payment = await _db.Payments.FirstOrDefaultAsync(p => p.Id == gatewayPaymentId, ct);
            if (payment is null || payment.Status != PaymentStatus.Pending)
                return ServiceResult<PayResultDto>.Fail(409, "PAYMENT_STATE_CHANGED", "وضعیت پرداخت تغییر کرده است");

            if (!req.Success)
            {
                payment.Status = PaymentStatus.Failed;
                if (walletPaymentId is not null)
                    await RefundWalletPaymentAsync(walletPaymentId.Value, userId, ct);
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return ServiceResult<PayResultDto>.Fail(502, "GATEWAY_ERROR", req.Error ?? "خطا در اتصال به درگاه");
            }

            payment.Authority = req.Authority;
            var booking = await _db.CourtBookings.Include(b => b.Participants).FirstAsync(b => b.Id == bookingId, ct);
            var participant = booking.Participants.First(p => p.PlayerProfileId == profileId);

            if (walletPortion > 0)
            {
                var paidTotal = await _db.Payments
                    .Where(p => p.BookingParticipantId == participant.Id && p.Status == PaymentStatus.Successful)
                    .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
                // C3: پرداخت ترکیبی تا تأیید درگاه نباید رزرو را Confirmed کند
                ApplyParticipantPaid(booking, participant, paidTotal, userId, now,
                    allowConfirm: !(dto.Method == PaymentMethod.Mixed && gatewayPortion > 0));
            }

            // تا باز بودن درگاه اسلات اشغال می‌ماند، ولی با سقف زمانی
            if (booking.Status == CourtBookingStatus.PendingPayment)
            {
                var cap = booking.CreatedAt.AddMinutes(GatewayHoldCapMinutes);
                var wanted = now.AddMinutes(HoldMinutes);
                booking.HoldExpiresAt = Min(cap, Max(booking.HoldExpiresAt, wanted));
            }

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return ServiceResult<PayResultDto>.Success(
                new PayResultDto("RedirectToGateway", walletPortion, gatewayPortion, req.PaymentUrl, payment.Id));
        }
    }

    private async Task RefundWalletPaymentAsync(int walletPaymentId, int userId, CancellationToken ct)
    {
        var walletPayment = await _db.Payments.FirstOrDefaultAsync(p => p.Id == walletPaymentId, ct);
        if (walletPayment is null || walletPayment.Status != PaymentStatus.Successful) return;
        var wallet = await _wallets.GetOrCreateAsync(userId, ct);
        if (await _wallets.CreditOnceAsync(wallet, walletPayment.Amount, LedgerEntryType.Refund, "Payment", walletPayment.Id,
                $"refund:gateway-request-failed:payment:{walletPayment.Id}", "بازگشت کسر کیف پول به دلیل خطای درگاه", ct))
            walletPayment.Status = PaymentStatus.Refunded;
    }

    private async Task RefundMatchWalletPaymentAsync(int walletPaymentId, int userId, CancellationToken ct)
    {
        var walletPayment = await _db.MatchPayments.FirstOrDefaultAsync(p => p.Id == walletPaymentId, ct);
        if (walletPayment is null || walletPayment.Status != MatchPaymentStatus.Paid) return;
        var wallet = await _wallets.GetOrCreateAsync(userId, ct);
        if (await _wallets.CreditOnceAsync(wallet, walletPayment.Amount, LedgerEntryType.Refund, "MatchPayment", walletPayment.Id,
                $"refund:gateway-request-failed:matchpayment:{walletPayment.Id}", "بازگشت کسر کیف پول به دلیل خطای درگاه", ct))
            walletPayment.Status = MatchPaymentStatus.Refunded;
    }

    // =====================================================================
    // پرداخت سهم بازیکنان مچ (فقط رزرو با پرداخت تقسیمی)
    // =====================================================================
    public async Task<ServiceResult<PayResultDto>> PayMatchShareAsync(int userId, int profileId, int matchId, PayDto dto, CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        int gatewayPaymentId;
        int? walletPaymentId = null;
        decimal walletPortion;
        decimal gatewayPortion;
        Match? match;

        // تراکنش کوتاه اول: اعتبارسنجی، کسر کیف پول و ثبت پرداخت درگاه در وضعیت Pending
        await using (var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            match = await _db.Matches.Include(m => m.Participants).Include(m => m.CourtBooking)
                .FirstOrDefaultAsync(m => m.Id == matchId && m.IsActive, ct);
            if (match is null) return ServiceResult<PayResultDto>.Fail(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");

            var booking = match.CourtBooking;
            if (booking is null || booking.PaymentMode != BookingPaymentMode.SplitPayment)
                return ServiceResult<PayResultDto>.Fail(409, "NO_SPLIT_PAYMENT", "این مچ پرداخت تقسیمی ندارد");
            if (booking.Status != CourtBookingStatus.Confirmed)
                return ServiceResult<PayResultDto>.Fail(409, "BOOKING_NOT_CONFIRMED", "پرداخت سهم‌ها پس از تأیید رزرو توسط سازنده ممکن است");
            if (match.PaymentDeadline is not null && match.PaymentDeadline <= now)
                return ServiceResult<PayResultDto>.Fail(409, "PAYMENT_DEADLINE_PASSED", "مهلت پرداخت تمام شده است");

            var me = match.Participants.FirstOrDefault(p => p.PlayerProfileId == profileId && p.Status == MatchParticipantStatus.Accepted);
            if (me is null) return ServiceResult<PayResultDto>.Fail(403, "NOT_PARTICIPANT", "شما شرکت‌کننده تأییدشده این مچ نیستید");
            if (match.CreatorPlayerProfileId == profileId)
                return ServiceResult<PayResultDto>.Fail(400, "CREATOR_PAYS_VIA_BOOKING", "سهم سازنده از مسیر پرداخت رزرو انجام می‌شود");

            var share = GetShare(match, me);
            if (share is null) return ServiceResult<PayResultDto>.Fail(409, "SHARE_NOT_SET", "سازنده هنوز سهم شما را تعیین نکرده است");
            if (share <= 0) return ServiceResult<PayResultDto>.Fail(409, "NO_SHARE_REQUIRED", "پرداختی برای شما لازم نیست");

            var paid = await _db.MatchPayments.Where(p => p.MatchParticipantId == me.Id && p.Status == MatchPaymentStatus.Paid)
                .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
            var remaining = share.Value - paid;
            if (remaining <= 0) return ServiceResult<PayResultDto>.Fail(409, "ALREADY_PAID", "سهم شما کامل پرداخت شده است");

            var amount = dto.Amount ?? remaining;
            if (amount <= 0 || amount > remaining) return ServiceResult<PayResultDto>.Fail(400, "INVALID_AMOUNT", "مبلغ معتبر نیست");

            // جلوگیری از ساخت چند پرداخت هم‌زمان درگاه برای یک شرکت‌کننده
            var pendingCutoff = now.AddMinutes(-PendingPaymentActiveMinutes);
            if (dto.Method != PaymentMethod.Wallet
                && await _db.MatchPayments.AnyAsync(p => p.MatchParticipantId == me.Id
                    && p.Status == MatchPaymentStatus.Pending && p.CreatedAt > pendingCutoff, ct))
                return ServiceResult<PayResultDto>.Fail(409, "PAYMENT_IN_PROGRESS", "یک پرداخت درگاه فعال برای این سهم وجود دارد");

            var plan = await PlanChargeAsync(userId, amount, dto, ct);
            if (!plan.Ok) return ServiceResult<PayResultDto>.Fail(plan.Status, plan.Code!, plan.Message!);

            walletPortion = plan.Value!.Wallet;
            gatewayPortion = plan.Value!.Gateway;
            me.ShareAmount = share;        // سهم لحظه پرداخت ثبت می‌شود
            var paidNow = 0m;

            if (walletPortion > 0)
            {
                var wallet = await _wallets.GetOrCreateAsync(userId, ct);
                if (!_wallets.TryDebit(wallet, walletPortion, LedgerEntryType.MatchSharePayment, "Match", match.Id, null, "پرداخت سهم مچ"))
                    return ServiceResult<PayResultDto>.Fail(402, "INSUFFICIENT_BALANCE", "موجودی کیف پول کافی نیست");

                var walletPayment = new MatchPayment
                {
                    MatchParticipantId = me.Id, Amount = walletPortion, Gateway = "Wallet",
                    TrackingCode = PaymentService.NewTrackingCode(), Status = MatchPaymentStatus.Paid, CreatedAt = now, PaidAt = now
                };
                _db.MatchPayments.Add(walletPayment);
                paidNow = walletPortion;
                await _db.SaveChangesAsync(ct);
                walletPaymentId = walletPayment.Id;
            }

            if (gatewayPortion <= 0)
            {
                await _db.SaveChangesAsync(ct);
                if (paidNow > 0) await CheckMatchFullyPaidAsync(match, ct);
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return ServiceResult<PayResultDto>.Success(new PayResultDto("Paid", paidNow, 0m, null, null));
            }

            var mp = new MatchPayment
            {
                MatchParticipantId = me.Id, Amount = gatewayPortion, Gateway = _payments.GatewayName,
                Status = MatchPaymentStatus.Pending, CreatedAt = now
            };
            _db.MatchPayments.Add(mp);
            await _db.SaveChangesAsync(ct);
            gatewayPaymentId = mp.Id;

            await tx.CommitAsync(ct);
        }

        // فراخوانی درگاه بیرون از تراکنش Serializable
        var req = await _payments.RequestAsync(gatewayPortion, $"سهم مچ #{matchId}", ct);
        _db.ChangeTracker.Clear();

        // تراکنش کوتاه دوم: ثبت نتیجه درگاه با بررسی idempotency
        await using (var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            var mp = await _db.MatchPayments.FirstOrDefaultAsync(p => p.Id == gatewayPaymentId, ct);
            if (mp is null || mp.Status != MatchPaymentStatus.Pending)
                return ServiceResult<PayResultDto>.Fail(409, "PAYMENT_STATE_CHANGED", "وضعیت پرداخت تغییر کرده است");

            if (!req.Success)
            {
                mp.Status = MatchPaymentStatus.Failed;
                if (walletPaymentId is not null)
                    await RefundMatchWalletPaymentAsync(walletPaymentId.Value, userId, ct);
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return ServiceResult<PayResultDto>.Fail(502, "GATEWAY_ERROR", req.Error ?? "خطا در اتصال به درگاه");
            }

            mp.Authority = req.Authority;
            await _db.SaveChangesAsync(ct);
            if (walletPortion > 0)
            {
                var matchForCheck = await _db.Matches.Include(m => m.Participants).Include(m => m.CourtBooking)
                    .FirstAsync(m => m.Id == matchId, ct);
                await CheckMatchFullyPaidAsync(matchForCheck, ct);
            }
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return ServiceResult<PayResultDto>.Success(
                new PayResultDto("RedirectToGateway", walletPortion, gatewayPortion, req.PaymentUrl, mp.Id));
        }
    }

    // سهم یک شرکت‌کننده؛ null یعنی هنوز تعیین نشده (حالت دلخواه)
    public static decimal? GetShare(Match match, MatchParticipant p)
    {
        if (match.CreatorPlayerProfileId == p.PlayerProfileId) return null;
        return match.CostSplitType switch
        {
            MatchCostSplitType.Equal => MatchMath.EqualShares(match.TotalCost, MatchMath.Capacity(match)).Others,
            MatchCostSplitType.CreatorPays => 0m,
            _ => p.ShareAmount,
        };
    }

    // =====================================================================
    // نتیجه تأیید شده درگاه
    // =====================================================================
    public async Task OnBookingPaymentVerifiedAsync(Payment payment, string? refId, CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var participant = await _db.BookingParticipants.FirstAsync(p => p.Id == payment.BookingParticipantId, ct);
        var booking = await _db.CourtBookings.Include(b => b.Participants).FirstAsync(b => b.Id == participant.CourtBookingId, ct);
        var userId = await _db.PlayerProfiles.Where(p => p.Id == participant.PlayerProfileId).Select(p => p.UserId).FirstAsync(ct);

        payment.Status = PaymentStatus.Successful;
        payment.TrackingCode = refId ?? PaymentService.NewTrackingCode();
        payment.PaidAt = now;

        // پرداخت بعد از انقضا/لغو: طبق سند بازپرداخت کامل و خودکار به کیف پول
        var stillValid = booking.Status == CourtBookingStatus.Confirmed
                         || (booking.Status == CourtBookingStatus.PendingPayment);
        if (!stillValid)
        {
            await RefundSingleAsync(booking.Id, participant.Id, payment, userId, 100m, RefundReason.PaymentAfterExpiry, ct);
            return;
        }

        var paid = await _db.Payments.Where(p => p.BookingParticipantId == participant.Id && p.Status == PaymentStatus.Successful && p.Id != payment.Id)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var totalPaid = paid + payment.Amount;
        if (totalPaid > participant.ShareAmount)
        {
            var excess = totalPaid - participant.ShareAmount;
            var wallet = await _wallets.GetOrCreateAsync(userId, ct);
            if (await _wallets.CreditOnceAsync(wallet, excess, LedgerEntryType.Refund, "Payment", payment.Id,
                    $"refund:overpayment:payment:{payment.Id}", "بازگشت اضافه‌پرداخت رزرو", ct))
            {
                Notifier.Add(_db, userId, NotificationType.Refund, "بازپرداخت", $"{excess:N0} تومان اضافه‌پرداخت به کیف پول شما برگشت");
            }
            totalPaid = participant.ShareAmount;
        }
        ApplyParticipantPaid(booking, participant, totalPaid, userId, now);
    }

    public async Task OnMatchPaymentVerifiedAsync(MatchPayment payment, string? refId, CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var participant = await _db.MatchParticipants.FirstAsync(p => p.Id == payment.MatchParticipantId, ct);
        var match = await _db.Matches.Include(m => m.Participants).Include(m => m.CourtBooking).FirstAsync(m => m.Id == participant.MatchId, ct);
        var userId = await _db.PlayerProfiles.Where(p => p.Id == participant.PlayerProfileId).Select(p => p.UserId).FirstAsync(ct);

        payment.Status = MatchPaymentStatus.Paid;
        payment.TrackingCode = refId ?? PaymentService.NewTrackingCode();
        payment.PaidAt = now;

        var booking = match.CourtBooking;
        if (booking is null || booking.Status != CourtBookingStatus.Confirmed)
        {
            var wallet = await _wallets.GetOrCreateAsync(userId, ct);
            if (await _wallets.CreditOnceAsync(wallet, payment.Amount, LedgerEntryType.Refund, "MatchPayment", payment.Id,
                    $"refund:matchpayment:{payment.Id}", "بازپرداخت پرداخت دیرهنگام", ct))
            {
                payment.Status = MatchPaymentStatus.Refunded;
                Notifier.Add(_db, userId, NotificationType.Refund, "بازپرداخت", $"{payment.Amount:N0} تومان به کیف پول شما برگشت");
            }
            return;
        }
        await CheckMatchFullyPaidAsync(match, ct);
    }

    public async Task OnPaymentFailedAsync(Payment? payment, MatchPayment? matchPayment)
    {
        if (payment is not null) payment.Status = PaymentStatus.Failed;
        if (matchPayment is not null) matchPayment.Status = MatchPaymentStatus.Failed;
        await Task.CompletedTask;
    }

    // وقتی سهم همه شرکت‌کنندگان پرداخت شد مچ قطعی می‌شود
    private async Task CheckMatchFullyPaidAsync(Match match, CancellationToken ct)
    {
        var due = match.Participants.Where(p => p.Status == MatchParticipantStatus.Accepted
                                                && p.PlayerProfileId != match.CreatorPlayerProfileId)
            .Select(p => (Participant: p, Share: GetShare(match, p) ?? 0m)).Where(x => x.Share > 0).ToList();

        foreach (var (p, share) in due)
        {
            var paid = await _db.MatchPayments.Where(x => x.MatchParticipantId == p.Id && x.Status == MatchPaymentStatus.Paid)
                .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
            if (paid < share) return;
        }
        if (match.Status is MatchStatus.Recruiting or MatchStatus.Full or MatchStatus.AwaitingPayment)
            match.Status = MatchStatus.Confirmed;
    }

    // وضعیت شرکت‌کننده و تأیید رزرو پس از هر پرداخت موفق
    private void ApplyParticipantPaid(CourtBooking booking, BookingParticipant participant, decimal paidTotal, int userId, DateTime now, bool allowConfirm = true)
    {
        participant.Status = paidTotal >= participant.ShareAmount ? BookingParticipantStatus.Paid
            : paidTotal > 0 ? BookingParticipantStatus.PartiallyPaid : participant.Status;

        if (allowConfirm
            && booking.Status == CourtBookingStatus.PendingPayment
            && participant.PlayerProfileId == booking.BookerPlayerProfileId
            && paidTotal >= booking.MinimumRequiredPayment)
        {
            booking.Status = CourtBookingStatus.Confirmed;
            booking.ConfirmedAt = now;
            _db.BookingStatusHistories.Add(new BookingStatusHistory
            {
                CourtBookingId = booking.Id, FromStatus = CourtBookingStatus.PendingPayment,
                ToStatus = CourtBookingStatus.Confirmed, CreatedAt = now
            });
            Notifier.Add(_db, userId, NotificationType.BookingConfirmed, "رزرو تأیید شد", "رزرو شما با موفقیت تأیید شد",
                JsonSerializer.Serialize(new { bookingId = booking.Id }));
        }
    }

    // =====================================================================
    // انقضای Hold
    // =====================================================================
    public async Task<int> ExpireStaleAsync(CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        await using var gate = await DatabaseAppLock.AcquireInProcessAsync(ct);
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await DatabaseAppLock.TryAcquireTransactionAsync(_db, "padelclub:booking-expiry", ct))
            return 0;

        var stale = await _db.CourtBookings
            .Where(b => b.Status == CourtBookingStatus.PendingPayment && b.HoldExpiresAt <= now)
            .OrderBy(b => b.Id).Take(200).ToListAsync(ct);
        foreach (var b in stale) await ExpireInternalAsync(b, ct);
        if (stale.Count > 0) await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return stale.Count;
    }

    // رزروهای تمام‌شده Completed می‌شوند (و امکان ثبت نظر باز می‌شود)
    public async Task<int> CompleteFinishedAsync(CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var done = await _db.CourtBookings
            .Where(b => (b.Status == CourtBookingStatus.Confirmed || b.Status == CourtBookingStatus.CheckedIn)
                        && b.CourtTimeSlot.EndTime <= now).Take(500).ToListAsync(ct);
        foreach (var b in done)
        {
            _db.BookingStatusHistories.Add(new BookingStatusHistory
            {
                CourtBookingId = b.Id, FromStatus = b.Status, ToStatus = CourtBookingStatus.Completed, CreatedAt = now
            });
            b.Status = CourtBookingStatus.Completed;
        }
        if (done.Count > 0) await _db.SaveChangesAsync(ct);
        return done.Count;
    }

    private async Task ExpireInternalAsync(CourtBooking booking, CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var from = booking.Status;

        // بخش‌های پرداخت‌شده (مثلا کیف پول) کامل برمی‌گردد
        await RefundAllAsync(booking, 100m, RefundReason.Other, ct);

        booking.Status = CourtBookingStatus.Expired;
        var slot = await _db.CourtTimeSlots.FirstAsync(s => s.Id == booking.CourtTimeSlotId, ct);
        slot.Status = CourtSlotStatus.Available;

        var participants = await _db.BookingParticipants.Where(p => p.CourtBookingId == booking.Id).ToListAsync(ct);
        foreach (var p in participants) p.Status = BookingParticipantStatus.Cancelled;

        // برای اینکه سازنده بتواند دوباره برای همین مچ رزرو بگیرد
        booking.MatchId = null;

        _db.BookingStatusHistories.Add(new BookingStatusHistory
        {
            CourtBookingId = booking.Id, FromStatus = from, ToStatus = CourtBookingStatus.Expired, Reason = "Hold expired", CreatedAt = now
        });
    }

    // =====================================================================
    // لغو و بازپرداخت
    // =====================================================================
    public async Task<ServiceResult<decimal>> CancelAsync(int bookingId, int actorUserId, int? actorProfileId, CancelActor actor, CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var booking = await _db.CourtBookings.Include(b => b.CourtTimeSlot).FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null) return ServiceResult<decimal>.Fail(404, "BOOKING_NOT_FOUND", "رزرو پیدا نشد");
        if (actor == CancelActor.Booker && booking.BookerPlayerProfileId != actorProfileId)
            return ServiceResult<decimal>.Fail(404, "BOOKING_NOT_FOUND", "رزرو پیدا نشد");

        if (booking.Status is not (CourtBookingStatus.PendingPayment or CourtBookingStatus.Confirmed))
            return ServiceResult<decimal>.Fail(409, "INVALID_STATE", "این رزرو قابل لغو نیست");
        if (booking.CourtTimeSlot.StartTime <= now)
            return ServiceResult<decimal>.Fail(409, "ALREADY_STARTED", "زمان رزرو شروع شده است");

        // درصد بازپرداخت
        decimal percent;
        if (actor != CancelActor.Booker || booking.Status == CourtBookingStatus.PendingPayment) percent = 100m;
        else
        {
            var json = await _db.BookingPriceSnapshots.Where(s => s.CourtBookingId == bookingId)
                .Select(s => s.CancellationPolicyJson).FirstAsync(ct);
            var tiers = JsonSerializer.Deserialize<List<TierDto>>(json) ?? DefaultTiers;
            var hours = (booking.CourtTimeSlot.StartTime - now).TotalHours;
            percent = tiers.OrderByDescending(t => t.MinHoursBeforeStart).FirstOrDefault(t => hours >= t.MinHoursBeforeStart)?.RefundPercent ?? 0m;
        }

        var reason = actor switch
        {
            CancelActor.Club => RefundReason.ClubCancellation,
            CancelActor.Admin => RefundReason.AdminCancellation,
            _ => RefundReason.UserCancellation,
        };
        var refunded = await RefundAllAsync(booking, percent, reason, ct);

        var from = booking.Status;
        booking.Status = actor switch
        {
            CancelActor.Club => CourtBookingStatus.CancelledByClub,
            CancelActor.Admin => CourtBookingStatus.CancelledByAdmin,
            _ => CourtBookingStatus.CancelledByUser,
        };
        booking.CourtTimeSlot.Status = CourtSlotStatus.Available;

        var participants = await _db.BookingParticipants.Where(p => p.CourtBookingId == bookingId).ToListAsync(ct);
        foreach (var p in participants) p.Status = BookingParticipantStatus.Cancelled;

        _db.BookingStatusHistories.Add(new BookingStatusHistory
        {
            CourtBookingId = bookingId, FromStatus = from, ToStatus = booking.Status, ChangedByUserId = actorUserId, CreatedAt = now
        });

        // مچ متصل به این رزرو هم لغو می‌شود
        if (booking.MatchId is int matchId)
        {
            var match = await _db.Matches.FirstOrDefaultAsync(m => m.Id == matchId, ct);
            if (match is not null && match.Status is not (MatchStatus.Cancelled or MatchStatus.Completed)) match.Status = MatchStatus.Cancelled;
            booking.MatchId = null;
        }

        // لغو توسط باشگاه: امتیاز منفی برای باشگاه
        if (actor == CancelActor.Club)
        {
            var clubId = await _db.Courts.Where(c => c.Id == booking.CourtTimeSlot.CourtId).Select(c => c.ClubId).FirstAsync(ct);
            _db.ScoreEvents.Add(new ScoreEvent
            {
                SubjectType = ScoreSubjectType.Club, ClubId = clubId, Delta = ClubCancelScore,
                Reason = ScoreReason.Cancellation, CourtBookingId = bookingId, CreatedAt = now
            });
        }

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ServiceResult<decimal>.Success(refunded);
    }

    // همه پرداخت‌های موفق رزرو (سازنده + سهم‌های مچ) به نسبت درصد به کیف پول خود پرداخت‌کننده برمی‌گردد
    private async Task<decimal> RefundAllAsync(CourtBooking booking, decimal percent, RefundReason reason, CancellationToken ct)
    {
        var total = 0m;

        var payments = await _db.Payments
            .Where(p => p.BookingParticipant.CourtBookingId == booking.Id
                && (p.Status == PaymentStatus.Successful || p.Status == PaymentStatus.PartiallyRefunded))
            .Select(p => new { Payment = p, p.BookingParticipantId, UserId = p.BookingParticipant.PlayerProfile.UserId })
            .ToListAsync(ct);
        foreach (var x in payments)
            total += await RefundSingleAsync(booking.Id, x.BookingParticipantId, x.Payment, x.UserId, percent, reason, ct);

        if (booking.MatchId is int matchId)
        {
            var shares = await _db.MatchPayments
                .Where(p => p.MatchParticipant.MatchId == matchId && p.Status == MatchPaymentStatus.Paid)
                .Select(p => new { Payment = p, UserId = p.MatchParticipant.PlayerProfile.UserId })
                .ToListAsync(ct);
            foreach (var x in shares)
            {
                var amount = decimal.Floor(x.Payment.Amount * percent / 100m);
                if (amount <= 0) continue;

                var wallet = await _wallets.GetOrCreateAsync(x.UserId, ct);
                if (!await _wallets.CreditOnceAsync(wallet, amount, LedgerEntryType.Refund, "MatchPayment", x.Payment.Id,
                        $"refund:matchpayment:{x.Payment.Id}", "بازپرداخت سهم مچ", ct)) continue;

                x.Payment.Status = percent >= 100m ? MatchPaymentStatus.Refunded : MatchPaymentStatus.PartiallyRefunded;
                _db.Refunds.Add(new Refund
                {
                    CourtBookingId = booking.Id, Amount = amount, RefundPercent = percent, Reason = reason,
                    Destination = RefundDestination.Wallet, Status = RefundStatus.Completed,
                    CreatedAt = _timeProvider.GetUtcNow().UtcDateTime, ProcessedAt = _timeProvider.GetUtcNow().UtcDateTime
                });
                Notifier.Add(_db, x.UserId, NotificationType.Refund, "بازپرداخت", $"{amount:N0} تومان به کیف پول شما برگشت");
                total += amount;
            }
        }
        return total;
    }

    private async Task<decimal> RefundSingleAsync(int bookingId, int participantId, Payment payment, int userId, decimal percent, RefundReason reason, CancellationToken ct)
    {
        var targetRefunded = Math.Min(payment.Amount, decimal.Floor(payment.Amount * percent / 100m));
        if (targetRefunded <= 0) return 0m;

        var alreadyRefunded = await _db.Refunds
            .Where(r => r.PaymentId == payment.Id && r.Status == RefundStatus.Completed)
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
        var amount = targetRefunded - alreadyRefunded;
        if (amount <= 0) return 0m;

        var totalRefunded = alreadyRefunded + amount;
        var idempotencyKey = $"refund:payment:{payment.Id}:{totalRefunded.ToString("0.####", CultureInfo.InvariantCulture)}";

        var wallet = await _wallets.GetOrCreateAsync(userId, ct);
        if (!await _wallets.CreditOnceAsync(wallet, amount, LedgerEntryType.Refund, "Payment", payment.Id,
                idempotencyKey, "بازپرداخت رزرو", ct)) return 0m;

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        payment.Status = totalRefunded >= payment.Amount
            ? PaymentStatus.Refunded
            : PaymentStatus.PartiallyRefunded;
        _db.Refunds.Add(new Refund
        {
            CourtBookingId = bookingId, BookingParticipantId = participantId, PaymentId = payment.Id, Amount = amount,
            RefundPercent = percent, Reason = reason, Destination = RefundDestination.Wallet, Status = RefundStatus.Completed,
            CreatedAt = now, ProcessedAt = now
        });
        Notifier.Add(_db, userId, NotificationType.Refund, "بازپرداخت", $"{amount:N0} تومان به کیف پول شما برگشت");
        return amount;
    }

    // =====================================================================
    // کمکی‌ها
    // =====================================================================
    private record ChargePlan(decimal Wallet, decimal Gateway);

    private async Task<ServiceResult<ChargePlan>> PlanChargeAsync(int userId, decimal amount, PayDto dto, CancellationToken ct)
    {
        switch (dto.Method)
        {
            case PaymentMethod.Wallet:
            {
                var w = await _wallets.GetOrCreateAsync(userId, ct);
                return w.Balance >= amount
                    ? ServiceResult<ChargePlan>.Success(new ChargePlan(amount, 0))
                    : ServiceResult<ChargePlan>.Fail(402, "INSUFFICIENT_BALANCE", "موجودی کیف پول کافی نیست");
            }
            case PaymentMethod.Gateway:
                return ServiceResult<ChargePlan>.Success(new ChargePlan(0, amount));
            default:
            {
                // ترکیبی: بخشی کیف پول، بقیه درگاه
                var w = await _wallets.GetOrCreateAsync(userId, ct);
                var part = Min(Min(dto.WalletAmount ?? w.Balance, w.Balance), amount);
                if (part < 0) part = 0;
                return ServiceResult<ChargePlan>.Success(new ChargePlan(part, amount - part));
            }
        }
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
    private static decimal Min(decimal a, decimal b) => a < b ? a : b;
    private static decimal Max(decimal a, decimal b) => a > b ? a : b;
}
