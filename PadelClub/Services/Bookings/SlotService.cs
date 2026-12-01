using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
namespace PadelClub.Services;


// طبق سند، اسلات‌ها از قبل ساخته نمی‌شوند؛ از ساعات کاری، تعطیلی‌ها، بلاک‌ها و رزروها محاسبه می‌شوند
public class SlotService
{
    private readonly AppDbContext _db;
    public SlotService(AppDbContext db) => _db = db;

    public static readonly CourtBookingStatus[] LiveWhenConfirmed =
        { CourtBookingStatus.Confirmed, CourtBookingStatus.CheckedIn, CourtBookingStatus.Completed, CourtBookingStatus.NoShow };

    // همه زمان‌ها در دیتابیس UTC هستند
    public static DateTime ToUtc(DateTime d) => d.Kind switch
    {
        DateTimeKind.Utc => d,
        DateTimeKind.Local => d.ToUniversalTime(),
        _ => DateTime.SpecifyKind(d, DateTimeKind.Utc),
    };

    private static readonly Lazy<TimeZoneInfo> IranZone = new(ResolveIranZone);

    // منطقه‌ی زمانی مرجع برای محاسبات تقویم محلی (سقف برداشت، برچسب روز)
    public static TimeZoneInfo IranTimeZone => IranZone.Value;

    private static TimeZoneInfo ResolveIranZone()
    {
        foreach (var id in new[] { "Iran Standard Time", "Asia/Tehran" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        // ایران از ۱۴۰۱ ساعت تابستانی ندارد؛ ثابت +۳:۳۰ فقط برای محیط‌های بدون داده‌ی tz
        return TimeZoneInfo.CreateCustomTimeZone("IRST", TimeSpan.FromHours(3.5), "IRST", "IRST");
    }

    // تفسیری که یک زمان محلی «تهران» را به UTC تبدیل می‌کند.
    // زمان نامعتبر (ساعتی که در تغییر ساعت حذف شده) عمداً رد می‌شود تا به‌جای جابه‌جایی خاموش، خطای ورودی برگردد.
    public static bool TryTehranLocalToUtc(DateTime value, out DateTime utc)
    {
        utc = default;
        var local = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        if (IranTimeZone.IsInvalidTime(local)) return false;
        utc = TimeZoneInfo.ConvertTimeToUtc(local, IranTimeZone);
        return true;
    }

    // شروع و پایان «روز محلی» به UTC — برای پنجره‌های روزانه (مثل سقف برداشت)
    public static (DateTime StartUtc, DateTime EndUtc) LocalDayBoundsUtc(DateTime utcNow, TimeZoneInfo tz)
    {
        var localDate = TimeZoneInfo.ConvertTimeFromUtc(utcNow, tz).Date;
        return (LocalMidnightUtc(localDate, tz), LocalMidnightUtc(localDate.AddDays(1), tz));
    }

    private static DateTime LocalMidnightUtc(DateTime localDate, TimeZoneInfo tz)
    {
        var midnight = DateTime.SpecifyKind(localDate.Date, DateTimeKind.Unspecified);
        // اگر نیمه‌شب در تغییر ساعت وجود نداشته باشد، اولین لحظه‌ی معتبر روز ملاک است
        while (tz.IsInvalidTime(midnight)) midnight = midnight.AddMinutes(15);
        return TimeZoneInfo.ConvertTimeToUtc(midnight, tz);
    }

    public Task<CourtInfo?> GetBookableCourtAsync(int courtId, CancellationToken ct)
        => _db.Courts.AsNoTracking()
            .Where(c => c.Id == courtId && c.IsActive && c.Club.IsActive && c.Club.Status == ClubStatus.Approved)
            .Select(c => new CourtInfo(c.Id, c.ClubId, c.Name, c.HourlyRate, c.MinimumBookingPayment))
            .FirstOrDefaultAsync(ct);

    public async Task<(ClubSettings Settings, TimeZoneInfo Tz)> GetTimingAsync(int clubId, CancellationToken ct)
    {
        // اگر باشگاه تنظیمات نداشته باشد مقادیر پیش‌فرض خود انتیتی استفاده می‌شود
        var settings = await _db.ClubSettings.AsNoTracking().FirstOrDefaultAsync(s => s.ClubId == clubId, ct)
                       ?? new ClubSettings { ClubId = clubId };
        TimeZoneInfo tz;
        try { tz = TimeZoneInfo.FindSystemTimeZoneById(settings.Timezone); }
        catch (TimeZoneNotFoundException) { tz = TimeZoneInfo.CreateCustomTimeZone("IRST", TimeSpan.FromHours(3.5), "IRST", "IRST"); }
        return (settings, tz);
    }

    public async Task<List<SlotDto>> GetSlotsAsync(CourtInfo court, ClubSettings settings, TimeZoneInfo tz, DateTime localDate, CancellationToken ct)
    {
        var date = localDate.Date;
        var now = DateTime.UtcNow;

        // ----- ساعات کاری: تنظیم اختصاصی زمین بر تنظیم باشگاه اولویت دارد -----
        var rows = await _db.OpeningHours.AsNoTracking()
            .Where(h => h.ClubId == court.ClubId && h.DayOfWeek == date.DayOfWeek && h.IsActive
                        && (h.CourtId == null || h.CourtId == court.Id))
            .ToListAsync(ct);
        var courtRows = rows.Where(h => h.CourtId == court.Id).ToList();
        var effective = courtRows.Count > 0 ? courtRows : rows;
        if (effective.Count == 0 || effective.Any(h => h.IsClosed)) return new List<SlotDto>();

        var windows = effective.Select(h => (Open: h.OpenTime, Close: h.CloseTime)).ToList();

        // ----- تعطیلی و ساعات ویژه -----
        var closures = await _db.ClubClosures.AsNoTracking()
            .Where(c => c.ClubId == court.ClubId && c.IsActive && (c.CourtId == null || c.CourtId == court.Id)
                        && c.StartDate <= date && c.EndDate >= date)
            .ToListAsync(ct);
        if (closures.Any(c => c.Type == ClosureType.Closed)) return new List<SlotDto>();
        var special = closures.FirstOrDefault(c => c.Type == ClosureType.SpecialHours && c.OpenTime != null && c.CloseTime != null);
        if (special is not null) windows = new() { (special.OpenTime!.Value, special.CloseTime!.Value) };

        // ----- ساخت اسلات‌های کاندید -----
        var minutes = settings.DefaultSlotDurationMinutes;
        var candidates = new List<(DateTime Start, DateTime End, DateTime LocalStart)>();
        foreach (var (open, closeRaw) in windows)
        {
            var close = closeRaw <= open ? closeRaw + TimeSpan.FromHours(24) : closeRaw;   // ساعات کاری شبانه
            for (var t = open; t + TimeSpan.FromMinutes(minutes) <= close; t += TimeSpan.FromMinutes(minutes))
            {
                var localStart = date + t;
                // زمانی که در تغییر ساعت وجود ندارد، اسلات هم وجود ندارد؛ به‌جای ۵۰۰ نادیده گرفته می‌شود
                if (tz.IsInvalidTime(DateTime.SpecifyKind(localStart, DateTimeKind.Unspecified))) continue;
                var startUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localStart, DateTimeKind.Unspecified), tz);
                candidates.Add((startUtc, startUtc.AddMinutes(minutes), localStart));
            }
        }
        if (candidates.Count == 0) return new List<SlotDto>();

        var lo = candidates.Min(c => c.Start);
        var hi = candidates.Max(c => c.End);

        // ----- کسر رزروها، Holdها و Blockها -----
        var blocks = await _db.CourtBlocks.AsNoTracking()
            .Where(b => b.CourtId == court.Id && b.StartTime < hi && b.EndTime > lo)
            .Select(b => new { b.StartTime, b.EndTime }).ToListAsync(ct);

        var taken = await _db.CourtTimeSlots.AsNoTracking()
            .Where(s => s.CourtId == court.Id && s.StartTime >= lo && s.StartTime < hi && s.Status != CourtSlotStatus.Available)
            .Select(s => new { s.Id, s.StartTime, s.Status }).ToListAsync(ct);
        var takenIds = taken.Select(s => s.Id).ToList();

        // Hold منقضی‌شده اسلات را اشغال نگه نمی‌دارد، حتی اگر Worker هنوز آزادش نکرده باشد
        var liveSlotIds = await _db.CourtBookings.AsNoTracking()
            .Where(b => takenIds.Contains(b.CourtTimeSlotId)
                        && ((b.Status == CourtBookingStatus.PendingPayment && b.HoldExpiresAt > now)
                            || LiveWhenConfirmed.Contains(b.Status)))
            .Select(b => b.CourtTimeSlotId).Distinct().ToListAsync(ct);

        var pricing = await LoadPricingAsync(court, ct);
        var result = new List<SlotDto>();
        foreach (var c in candidates.OrderBy(c => c.Start))
        {
            var slotRow = taken.FirstOrDefault(s => s.StartTime == c.Start);
            var isTaken = slotRow is not null && (slotRow.Status == CourtSlotStatus.Blocked || liveSlotIds.Contains(slotRow.Id));
            var isBlocked = blocks.Any(b => b.StartTime < c.End && b.EndTime > c.Start);
            var tooSoon = c.Start < now.AddMinutes(settings.MinNoticeMinutes);
            var tooFar = c.Start > now.AddDays(settings.AdvanceBookingDays);

            var price = ComputePrice(court, pricing, c.LocalStart, c.Start, minutes, now);
            result.Add(new SlotDto(c.Start, c.End, price, !(isTaken || isBlocked || tooSoon || tooFar)));
        }
        return result;
    }

    // ---------- قیمت‌گذاری ----------
    public record PricingContext(List<PriceRule> Rules, List<PriceModifier> Modifiers);

    public async Task<PricingContext> LoadPricingAsync(CourtInfo court, CancellationToken ct)
    {
        var rules = await _db.PriceRules.AsNoTracking().Where(r => r.CourtId == court.Id && r.IsActive).ToListAsync(ct);
        var mods = await _db.PriceModifiers.AsNoTracking()
            .Where(m => m.ClubId == court.ClubId && m.IsActive && (m.CourtId == null || m.CourtId == court.Id)).ToListAsync(ct);
        return new PricingContext(rules, mods);
    }

    // اولویت: Date Override، سپس Time Rule، سپس قیمت پایه زمین؛ بعد ضریب Early Bird و Last-minute
    // Price در قوانین یعنی قیمت یک ساعت
    public static decimal ComputePrice(CourtInfo court, PricingContext ctx, DateTime localStart, DateTime startUtc, int minutes, DateTime nowUtc)
    {
        var tod = localStart.TimeOfDay;

        var hourly = ctx.Rules
            .Where(r => r.RuleType == PriceRuleType.DateOverride && r.Date?.Date == localStart.Date
                        && (r.StartTime == null || r.EndTime == null || (tod >= r.StartTime && tod < r.EndTime)))
            .OrderBy(r => r.Priority).Select(r => (decimal?)r.Price).FirstOrDefault();

        hourly ??= ctx.Rules
            .Where(r => r.RuleType == PriceRuleType.TimeRule && (r.DayOfWeek == null || r.DayOfWeek == localStart.DayOfWeek)
                        && r.StartTime != null && r.EndTime != null && tod >= r.StartTime && tod < r.EndTime)
            .OrderBy(r => r.Priority).Select(r => (decimal?)r.Price).FirstOrDefault();

        var price = (hourly ?? court.HourlyRate) * minutes / 60m;

        var hoursUntil = (decimal)(startUtc - nowUtc).TotalHours;
        var percent = ctx.Modifiers.Where(m =>
                (m.Type == PriceModifierType.EarlyBird && hoursUntil >= m.ThresholdHours) ||
                (m.Type == PriceModifierType.LastMinute && hoursUntil <= m.ThresholdHours))
            .Sum(m => m.Percent);

        if (percent != 0) price *= 1 - percent / 100m;
        return price < 0 ? 0 : decimal.Ceiling(price);
    }
}
