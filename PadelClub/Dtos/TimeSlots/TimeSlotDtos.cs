using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record TimeSlotDto(int Id, int GroupId, string Time, string EndTime, string Label, int SortOrder, bool IsActive);

public record TimeSlotGroupDto(int Id, string Title, string Slug, int SortOrder, bool IsActive, List<TimeSlotDto> Slots);

public sealed class TimeSlotGroupUpsertDto
{
    [Required, MaxLength(100)] public string Title { get; set; } = null!;
    [MaxLength(100)] public string? Slug { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class TimeSlotUpsertDto
{
    [Required, MaxLength(5)] public string Time { get; set; } = null!;
    [MaxLength(5)] public string? EndTime { get; set; }
    [MaxLength(50)] public string? Label { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class BulkGenerateSlotsDto
{
    // ساعت شروع شامل و ساعت پایان انحصاری؛ مثلاً 6 تا 12 اسلات‌های 06:00 تا 11:00 را می‌سازد
    [Range(0, 23)] public int StartHour { get; set; }
    [Range(1, 24)] public int EndHour { get; set; }
}

public record BulkGenerateResultDto(int GroupId, int Created, int Skipped, List<TimeSlotDto> Slots);

public static class TimeSlotDtos
{
    public static TimeSlotDto ToDto(Entities.TimeSlot x)
        => new(x.Id, x.GroupId, x.Time, x.EndTime, x.Label, x.SortOrder, x.IsActive);

    public static TimeSlotGroupDto ToDto(Entities.TimeSlotGroup x, bool activeOnly = false)
        => new(x.Id, x.Title, x.Slug, x.SortOrder, x.IsActive,
            x.Slots.Where(s => !activeOnly || s.IsActive)
                .OrderBy(s => s.Time).ThenBy(s => s.SortOrder).Select(ToDto).ToList());
}
