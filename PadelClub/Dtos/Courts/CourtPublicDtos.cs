namespace PadelClub.Dtos;

public record CourtDetailDto(CourtCardDto Card, string? Description, decimal MinimumBookingPayment,
    List<ClubImageDto> Images, List<ReviewDto> Reviews, CourtSpecsDto? Specs = null);

public record CourtSpecsDto(int CourtId, int SportId, string SportName, string? SportIconUrl, bool IsIndoor,
    string? SurfaceType, bool HasLighting, List<string> Amenities, decimal HourlyRate, decimal MinimumBookingPayment,
    int ClubId, string ClubName, string? RulesNotes);

// تعداد ساعت‌های خالی هر روز برای تقویم صفحه زمین
public record DayAvailabilityDto(DateTime Date, int FreeSlots, decimal? MinPrice);

public record BatchAvailabilityItemDto(int CourtId, DateTime Date, int AvailableSlotsCount);

public sealed class BatchAvailabilityRequestDto
{
    [System.ComponentModel.DataAnnotations.Required]
    public List<int> CourtIds { get; set; } = new();
    public DateTime Date { get; set; }
    [System.ComponentModel.DataAnnotations.RegularExpression("^([01][0-9]|2[0-3]):[0-5][0-9]$")]
    public string? Time { get; set; }
}

public record SlotMatrixSlotDto(string Time, string EndTime, string Label, DateTime? StartTimeUtc,
    DateTime? EndTimeUtc, decimal? Price, string Status, bool Available);

public record SlotMatrixGroupDto(int Id, string Title, string Slug, int SortOrder, List<SlotMatrixSlotDto> Slots);

public record CourtSlotMatrixDto(int CourtId, string CourtName, DateTime Date, List<SlotMatrixGroupDto> Groups);
