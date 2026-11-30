namespace PadelClub.Dtos;

public record CourtDetailDto(CourtCardDto Card, string? Description, decimal MinimumBookingPayment,
    List<ClubImageDto> Images, List<ReviewDto> Reviews);

// تعداد ساعت‌های خالی هر روز برای تقویم صفحه زمین
public record DayAvailabilityDto(DateTime Date, int FreeSlots, decimal? MinPrice);
