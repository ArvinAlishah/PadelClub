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

    public static bool IsDateOnly(DateTime value)
        => value.Kind == DateTimeKind.Unspecified && value.TimeOfDay == TimeSpan.Zero;

    public static DateTime StartOfLocalDayUtc(DateTime localDate, TimeZoneInfo tz)
        => LocalMidnightUtc(localDate.Date, tz);

    // پایان انحصاری روز محلی؛ تا این لحظه همه‌ی روز انتخاب‌شده شامل می‌شود
    public static DateTime EndOfLocalDayExclusiveUtc(DateTime localDate, TimeZoneInfo tz)
        => LocalMidnightUtc(localDate.Date.AddDays(1), tz);

    public static TimeZoneInfo ResolveTimeZone(string? timezoneId)
    {
        if (!string.IsNullOrWhiteSpace(timezoneId))
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(timezoneId); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return IranTimeZone;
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
        return (settings, ResolveTimeZone(settings.Timezone));
    }

    public async Task<List<SlotDto>> GetSlotsAsync(CourtInfo court, ClubSettings settings, TimeZoneInfo tz, DateTime localDate, CancellationToken ct)
    {
        var byDate = await GetSlotsForDatesAsync(court, settings, tz, new[] { localDate }, ct);
        return byDate.TryGetValue(localDate.Date, out var slots) ? slots : new List<SlotDto>();
    }

    // محاسبه‌ی اسلات‌های چند تاریخ با یک دسته کوئری (به‌جای حلقه‌ی N+1 روی GetSlotsAsync)
    public async Task<Dictionary<DateTime, List<SlotDto>>> GetSlotsForDatesAsync(
        CourtInfo court, ClubSettings settings, TimeZoneInfo tz, IEnumerable<DateTime> localDates, CancellationToken ct)
    {
        var dates = localDates.Select(d => d.Date).Distinct().OrderBy(d => d).ToList();
        var result = dates.ToDictionary(d => d, _ => new List<SlotDto>());
        if (dates.Count == 0) return result;

        var now = DateTime.UtcNow;
        var minutes = settings.DefaultSlotDurationMinutes;

        // ----- ساعات کاری: تنظیم اختصاصی زمین بر تنظیم باشگاه اولویت دارد -----
        var dayOfWeeks = dates.Select(d => d.DayOfWeek).Distinct().ToList();
        var hourRows = await _db.OpeningHours.AsNoTracking()
            .Where(h => h.ClubId == court.ClubId && dayOfWeeks.Contains(h.DayOfWeek) && h.IsActive
                        && (h.CourtId == null || h.CourtId == court.Id))
            .ToListAsync(ct);

        // ----- تعطیلی و ساعات ویژه در بازه‌ی همه‌ی تاریخ‌های کاندید -----
        var minDate = dates[0];
        var maxDate = dates[^1];
        var closures = await _db.ClubClosures.AsNoTracking()
            .Where(c => c.ClubId == court.ClubId && c.IsActive && (c.CourtId == null || c.CourtId == court.Id)
                        && c.StartDate <= maxDate && c.EndDate >= minDate)
            .ToListAsync(ct);

        // ----- ساخت اسلات‌های کاندید برای هر تاریخ -----
        var candidatesByDate = new Dictionary<DateTime, List<(DateTime Start, DateTime End, DateTime LocalStart)>>();
        var allCandidates = new List<(DateTime Start, DateTime End, DateTime LocalStart)>();
        foreach (var date in dates)
        {
            var rows = hourRows.Where(h => h.DayOfWeek == date.DayOfWeek).ToList();
            var courtRows = rows.Where(h => h.CourtId == court.Id).ToList();
            var effective = courtRows.Count > 0 ? courtRows : rows;
            if (effective.Count == 0 || effective.Any(h => h.IsClosed)) continue;

            var windows = effective.Select(h => (Open: h.OpenTime, Close: h.CloseTime)).ToList();

            var dateClosures = closures.Where(c => c.StartDate <= date && c.EndDate >= date).ToList();
            if (dateClosures.Any(c => c.Type == ClosureType.Closed)) continue;
            var special = dateClosures.FirstOrDefault(c => c.Type == ClosureType.SpecialHours && c.OpenTime != null && c.CloseTime != null);
            if (special is not null) windows = new() { (special.OpenTime!.Value, special.CloseTime!.Value) };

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
            if (candidates.Count == 0) continue;
            candidatesByDate[date] = candidates;
            allCandidates.AddRange(candidates);
        }
        if (allCandidates.Count == 0) return result;

        var lo = allCandidates.Min(c => c.Start);
        var hi = allCandidates.Max(c => c.End);

        // ----- کسر رزروها، Holdها و Blockها در یک بازه‌ی واحد -----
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
        foreach (var (date, candidates) in candidatesByDate)
        {
            var resultForDate = result[date];
            foreach (var c in candidates.OrderBy(c => c.Start))
            {
                var slotRow = taken.FirstOrDefault(s => s.StartTime == c.Start);
                var isTaken = slotRow is not null && (slotRow.Status == CourtSlotStatus.Blocked || liveSlotIds.Contains(slotRow.Id));
                var isBlocked = blocks.Any(b => b.StartTime < c.End && b.EndTime > c.Start);
                var tooSoon = c.Start < now.AddMinutes(settings.MinNoticeMinutes);
                var tooFar = c.Start > now.AddDays(settings.AdvanceBookingDays);

                var price = ComputePrice(court, pricing, c.LocalStart, c.Start, minutes, now);
                resultForDate.Add(new SlotDto(c.Start, c.End, price, !(isTaken || isBlocked || tooSoon || tooFar)));
            }
        }
        return result;
    }

    // شمارش زنده‌ی اسلات‌های خالی چند زمین در یک تاریخ با تعداد ثابتی کوئری (بدون N+1)
    public async Task<Dictionary<int, int>> GetBatchAvailableCountsAsync(
        IReadOnlyCollection<int> courtIds, DateTime localDate, string? timeFilter, CancellationToken ct)
    {
        var requested = courtIds.Where(id => id > 0).Distinct().Take(100).ToList();
        var counts = requested.ToDictionary(id => id, _ => 0);
        if (requested.Count == 0) return counts;

        var courts = await _db.Courts.AsNoTracking()
            .Where(c => requested.Contains(c.Id) && c.IsActive && c.Club.IsActive && c.Club.Status == ClubStatus.Approved)
            .Select(c => new CourtInfo(c.Id, c.ClubId, c.Name, c.HourlyRate, c.MinimumBookingPayment))
            .ToListAsync(ct);
        if (courts.Count == 0) return counts;

        var clubIds = courts.Select(c => c.ClubId).Distinct().ToList();
        var date = localDate.Date;
        var now = DateTime.UtcNow;

        var settingsRows = await _db.ClubSettings.AsNoTracking().Where(s => clubIds.Contains(s.ClubId)).ToListAsync(ct);
        var settingsByClub = settingsRows.GroupBy(s => s.ClubId).ToDictionary(g => g.Key, g => g.First());
        var hourRows = await _db.OpeningHours.AsNoTracking()
            .Where(h => clubIds.Contains(h.ClubId) && h.DayOfWeek == date.DayOfWeek && h.IsActive)
            .ToListAsync(ct);
        var closures = await _db.ClubClosures.AsNoTracking()
            .Where(c => clubIds.Contains(c.ClubId) && c.IsActive && c.StartDate <= date && c.EndDate >= date)
            .ToListAsync(ct);
        var rulesRows = await _db.PriceRules.AsNoTracking()
            .Where(r => requested.Contains(r.CourtId) && r.IsActive).ToListAsync(ct);
        var modsRows = await _db.PriceModifiers.AsNoTracking()
            .Where(m => clubIds.Contains(m.ClubId) && m.IsActive).ToListAsync(ct);

        var candidatesByCourt = new Dictionary<int, List<(DateTime Start, DateTime End, DateTime LocalStart)>>();
        var tzByCourt = new Dictionary<int, TimeZoneInfo>();
        var settingsByCourt = new Dictionary<int, ClubSettings>();
        foreach (var court in courts)
        {
            var settings = settingsByClub.TryGetValue(court.ClubId, out var s) ? s : new ClubSettings { ClubId = court.ClubId };
            settingsByCourt[court.Id] = settings;
            var tz = ResolveTimeZone(settings.Timezone);
            tzByCourt[court.Id] = tz;
            var minutes = settings.DefaultSlotDurationMinutes;

            var rows = hourRows.Where(h => h.ClubId == court.ClubId).ToList();
            var courtRows = rows.Where(h => h.CourtId == court.Id).ToList();
            var effective = courtRows.Count > 0 ? courtRows : rows;
            if (effective.Count == 0 || effective.Any(h => h.IsClosed)) continue;
            var windows = effective.Select(h => (Open: h.OpenTime, Close: h.CloseTime)).ToList();

            var dateClosures = closures.Where(c => c.ClubId == court.ClubId && (c.CourtId == null || c.CourtId == court.Id)).ToList();
            if (dateClosures.Any(c => c.Type == ClosureType.Closed)) continue;
            var special = dateClosures.FirstOrDefault(c => c.Type == ClosureType.SpecialHours && c.OpenTime != null && c.CloseTime != null);
            if (special is not null) windows = new() { (special.OpenTime!.Value, special.CloseTime!.Value) };

            var candidates = new List<(DateTime Start, DateTime End, DateTime LocalStart)>();
            foreach (var (open, closeRaw) in windows)
            {
                var close = closeRaw <= open ? closeRaw + TimeSpan.FromHours(24) : closeRaw;
                for (var t = open; t + TimeSpan.FromMinutes(minutes) <= close; t += TimeSpan.FromMinutes(minutes))
                {
                    var localStart = date + t;
                    if (tz.IsInvalidTime(DateTime.SpecifyKind(localStart, DateTimeKind.Unspecified))) continue;
                    var startUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localStart, DateTimeKind.Unspecified), tz);
                    candidates.Add((startUtc, startUtc.AddMinutes(minutes), localStart));
                }
            }
            if (candidates.Count > 0) candidatesByCourt[court.Id] = candidates;
        }
        if (candidatesByCourt.Count == 0) return counts;

        var lo = candidatesByCourt.Values.SelectMany(x => x).Min(c => c.Start);
        var hi = candidatesByCourt.Values.SelectMany(x => x).Max(c => c.End);

        var blocks = await _db.CourtBlocks.AsNoTracking()
            .Where(b => requested.Contains(b.CourtId) && b.StartTime < hi && b.EndTime > lo)
            .Select(b => new { b.CourtId, b.StartTime, b.EndTime }).ToListAsync(ct);
        var taken = await _db.CourtTimeSlots.AsNoTracking()
            .Where(s => requested.Contains(s.CourtId) && s.StartTime >= lo && s.StartTime < hi && s.Status != CourtSlotStatus.Available)
            .Select(s => new { s.Id, s.CourtId, s.StartTime, s.Status }).ToListAsync(ct);
        var takenIds = taken.Select(s => s.Id).ToList();
        var liveSlotIds = await _db.CourtBookings.AsNoTracking()
            .Where(b => takenIds.Contains(b.CourtTimeSlotId)
                        && ((b.Status == CourtBookingStatus.PendingPayment && b.HoldExpiresAt > now)
                            || LiveWhenConfirmed.Contains(b.Status)))
            .Select(b => b.CourtTimeSlotId).Distinct().ToListAsync(ct);

        foreach (var court in courts)
        {
            if (!candidatesByCourt.TryGetValue(court.Id, out var candidates)) continue;
            var settings = settingsByCourt[court.Id];
            var pricing = new PricingContext(
                rulesRows.Where(r => r.CourtId == court.Id).ToList(),
                modsRows.Where(m => m.ClubId == court.ClubId && (m.CourtId == null || m.CourtId == court.Id)).ToList());
            var courtTaken = taken.Where(t => t.CourtId == court.Id).ToList();
            var courtBlocks = blocks.Where(b => b.CourtId == court.Id).ToList();
            var count = 0;
            foreach (var c in candidates)
            {
                if (!string.IsNullOrWhiteSpace(timeFilter) && c.LocalStart.ToString("HH:mm") != timeFilter) continue;
                var slotRow = courtTaken.FirstOrDefault(s => s.StartTime == c.Start);
                var isTaken = slotRow is not null && (slotRow.Status == CourtSlotStatus.Blocked || liveSlotIds.Contains(slotRow.Id));
                var isBlocked = courtBlocks.Any(b => b.StartTime < c.End && b.EndTime > c.Start);
                var tooSoon = c.Start < now.AddMinutes(settings.MinNoticeMinutes);
                var tooFar = c.Start > now.AddDays(settings.AdvanceBookingDays);
                if (!(isTaken || isBlocked || tooSoon || tooFar)) count++;
            }
            counts[court.Id] = count;
        }
        return counts;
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
