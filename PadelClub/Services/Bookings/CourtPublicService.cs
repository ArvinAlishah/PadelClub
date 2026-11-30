using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// صفحه‌ی عمومی زمین: جزئیات و تقویم ساعت‌های خالی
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
                Images = c.Images.OrderBy(i => i.DisplayOrder).Select(i => new ClubImageDto(i.ImageUrl, i.IsMain, i.DisplayOrder)).ToList()
            }).FirstAsync(ct);
        var reviews = await cards.CourtReviewsAsync(courtId, 5, ct);

        return ServiceResult<CourtDetailDto>.Success(new CourtDetailDto(card, extra.Description, extra.MinimumBookingPayment, extra.Images, reviews));
    }

    // برای هر روز: چند ساعت خالی هست و ارزان‌ترینشان چند است. تاریخ به وقت باشگاه
    public async Task<ServiceResult<List<DayAvailabilityDto>>> GetDaySummariesAsync(int courtId, DateTime? from, int days, CancellationToken ct)
    {
        var court = await slots.GetBookableCourtAsync(courtId, ct);
        if (court is null) return ServiceResult<List<DayAvailabilityDto>>.Fail(404, "COURT_NOT_FOUND", "زمین پیدا نشد");

        days = days < 1 ? 7 : days > MaxSummaryDays ? MaxSummaryDays : days;
        var (settings, tz) = await slots.GetTimingAsync(court.ClubId, ct);
        var start = (from ?? TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, tz)).Date;

        var result = new List<DayAvailabilityDto>();
        for (var i = 0; i < days; i++)
        {
            var date = start.AddDays(i);
            var free = (await slots.GetSlotsAsync(court, settings, tz, date, ct)).Where(s => s.Available).ToList();
            result.Add(new DayAvailabilityDto(date, free.Count, free.Count == 0 ? null : free.Min(s => s.Price)));
        }
        return ServiceResult<List<DayAvailabilityDto>>.Success(result);
    }
}
