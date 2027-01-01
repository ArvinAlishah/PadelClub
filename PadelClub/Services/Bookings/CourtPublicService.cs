using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Dtos;

namespace PadelClub.Services;

// صفحه‌ی عمومی زمین: جزئیات، مشخصات ساختاریافته، ماتریس اسلات‌ها و تقویم ساعت‌های خالی
public class CourtPublicService(AppDbContext db, CardQueryService cards, SlotService slots, TimeProvider time)
{
    private const int MaxSummaryDays = 14;

    public async Task<ServiceResult<CourtDetailDto>> GetDetailAsync(int courtId, CancellationToken ct)
    {
        var card = (await cards.CourtCardsAsync(cards.PublicCourts().Where(c => c.Id == courtId), 1, ct)).FirstOrDefault();
        if (card is null) return ServiceResult<CourtDetailDto>.Fail(404, "COURT_NOT_FOUND", "زمین پیدا نشد");

        var extra = await db.Courts.AsNoTracking().Where(c => c.Id == courtId)
            .Select(c => new
            {
                c.Description, c.MinimumBookingPayment,
                c.SportId, SportName = c.Sport.Name, SportIconUrl = c.Sport.IconUrl,
                c.IsIndoor, c.SurfaceType, c.HasLighting, c.Features, c.HourlyRate,
                c.ClubId, ClubName = c.Club.Name, c.RulesNotes,
                Images = c.Images.OrderBy(i => i.DisplayOrder).Select(i => new ClubImageDto(i.ImageUrl, i.IsMain, i.DisplayOrder)).ToList()
            }).FirstAsync(ct);
        var reviews = await cards.CourtReviewsAsync(courtId, 5, ct);
        var specs = new CourtSpecsDto(extra.SportId == 0 ? courtId : courtId, extra.SportId, extra.SportName, extra.SportIconUrl,
            extra.IsIndoor, extra.SurfaceType, extra.HasLighting, extra.Features, extra.HourlyRate, extra.MinimumBookingPayment,
            extra.ClubId, extra.ClubName, extra.RulesNotes);

        return ServiceResult<CourtDetailDto>.Success(new CourtDetailDto(card, extra.Description, extra.MinimumBookingPayment,
            extra.Images, reviews, specs));
    }

    // ماتریس اسلات‌ها برای تاریخ انتخاب‌شده بر اساس گروه‌های زمانی تعریف‌شده در پنل مدیریت
    public async Task<ServiceResult<CourtSlotMatrixDto>> GetSlotMatrixAsync(int courtId, DateTime? date, CancellationToken ct)
    {
        var court = await slots.GetBookableCourtAsync(courtId, ct);
        if (court is null) return ServiceResult<CourtSlotMatrixDto>.Fail(404, "COURT_NOT_FOUND", "زمین پیدا نشد");

        var (settings, tz) = await slots.GetTimingAsync(court.ClubId, ct);
        var localDate = (date ?? TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, tz)).Date;
        var byDate = await slots.GetSlotsForDatesAsync(court, settings, tz, new[] { localDate }, ct);
        var daySlots = byDate.TryGetValue(localDate, out var list) ? list : new List<SlotDto>();
        var byTime = daySlots.GroupBy(s => TimeZoneInfo.ConvertTimeFromUtc(SlotService.ToUtc(s.StartTime), tz).ToString("HH:mm"))
            .ToDictionary(g => g.Key, g => g.First());

        var groups = await db.TimeSlotGroups.AsNoTracking().Where(g => g.IsActive)
            .Include(g => g.Slots.Where(s => s.IsActive))
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Id).ToListAsync(ct);

        var resultGroups = groups.Select(group => new SlotMatrixGroupDto(group.Id, group.Title, group.Slug, group.SortOrder,
            group.Slots.OrderBy(s => s.Time).ThenBy(s => s.SortOrder).Select(slot =>
            {
                if (!byTime.TryGetValue(slot.Time, out var real))
                    return new SlotMatrixSlotDto(slot.Time, slot.EndTime, slot.Label, null, null, null, "booked", false);
                return new SlotMatrixSlotDto(slot.Time, slot.EndTime, slot.Label,
                    real.StartTime, real.EndTime, real.Price, real.Available ? "free" : "booked", real.Available);
            }).ToList())).ToList();

        return ServiceResult<CourtSlotMatrixDto>.Success(new CourtSlotMatrixDto(courtId, court.Name, localDate, resultGroups));
    }

    public async Task<ServiceResult<List<BatchAvailabilityItemDto>>> GetBatchAvailabilityAsync(
        IEnumerable<int>? courtIds, DateTime? date, string? timeFilter, CancellationToken ct)
    {
        var ids = (courtIds ?? Enumerable.Empty<int>()).Where(id => id > 0).Distinct().Take(100).ToList();
        if (ids.Count == 0)
            return ServiceResult<List<BatchAvailabilityItemDto>>.Fail(400, "INVALID_COURT_IDS", "شناسه زمین‌ها را وارد کنید");
        if (!string.IsNullOrWhiteSpace(timeFilter) &&
            !TimeOnly.TryParseExact(timeFilter.Trim(), "HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _))
            return ServiceResult<List<BatchAvailabilityItemDto>>.Fail(400, "INVALID_TIME", "ساعت باید به قالب HH:mm باشد");

        var localDate = (date ?? TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, SlotService.IranTimeZone)).Date;
        var counts = await slots.GetBatchAvailableCountsAsync(ids, localDate, timeFilter?.Trim(), ct);
        var items = ids.Select(id => new BatchAvailabilityItemDto(id, localDate, counts.GetValueOrDefault(id))).ToList();
        return ServiceResult<List<BatchAvailabilityItemDto>>.Success(items);
    }

    // برای هر روز: چند ساعت خالی هست و ارزان‌ترینشان چند است. تاریخ به وقت باشگاه
    public async Task<ServiceResult<List<DayAvailabilityDto>>> GetDaySummariesAsync(int courtId, DateTime? from, int days, CancellationToken ct)
    {
        var court = await slots.GetBookableCourtAsync(courtId, ct);
        if (court is null) return ServiceResult<List<DayAvailabilityDto>>.Fail(404, "COURT_NOT_FOUND", "زمین پیدا نشد");

        days = days < 1 ? 7 : days > MaxSummaryDays ? MaxSummaryDays : days;
        var (settings, tz) = await slots.GetTimingAsync(court.ClubId, ct);
        var start = (from ?? TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, tz)).Date;

        var dates = Enumerable.Range(0, days).Select(i => start.AddDays(i)).ToList();
        var byDate = await slots.GetSlotsForDatesAsync(court, settings, tz, dates, ct);
        var result = new List<DayAvailabilityDto>(days);
        foreach (var date in dates)
        {
            var daySlots = byDate.TryGetValue(date.Date, out var list) ? list : new List<SlotDto>();
            var free = daySlots.Where(s => s.Available).ToList();
            result.Add(new DayAvailabilityDto(date, free.Count, free.Count == 0 ? null : free.Min(s => s.Price)));
        }
        return ServiceResult<List<DayAvailabilityDto>>.Success(result);
    }
}
