using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public sealed record ClubScheduleDto(
    int ClubId,
    string ClubName,
    int DefaultSlotDurationMinutes,
    int AdvanceBookingDays,
    int MinNoticeMinutes,
    IReadOnlyList<WeeklyOpeningHourDto> WeeklyHours,
    IReadOnlyList<ClubClosureDto> Closures,
    IReadOnlyList<CourtWeeklyScheduleDto> CourtSchedules);

public sealed record WeeklyOpeningHourDto(
    int DayOfWeek,
    string OpenTime,
    string CloseTime,
    bool IsClosed);

public sealed record CourtWeeklyScheduleDto(
    int CourtId,
    string CourtName,
    bool HasCustomHours,
    IReadOnlyList<WeeklyOpeningHourDto> WeeklyHours);

public sealed class WeeklyScheduleUpsertDto
{
    public int? CourtId { get; set; }
    [Required, MinLength(7), MaxLength(7)]
    public List<WeeklyOpeningHourInputDto> Hours { get; set; } = new();
}

public sealed class WeeklyOpeningHourInputDto
{
    [Range(0, 6)] public int DayOfWeek { get; set; }
    [Required] public string OpenTime { get; set; } = "09:00";
    [Required] public string CloseTime { get; set; } = "23:00";
    public bool IsClosed { get; set; }
}

public sealed class ClubClosureCreateDto
{
    [Range(1, 2)] public int Type { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string? OpenTime { get; set; }
    public string? CloseTime { get; set; }
    [MaxLength(1000)] public string? Reason { get; set; }
    public int? CourtId { get; set; }
}

public sealed record ClubClosureDto(
    int Id,
    int? CourtId,
    int Type,
    string StartDate,
    string EndDate,
    string? OpenTime,
    string? CloseTime,
    string? Reason,
    string? CourtName);

public sealed class ClubScheduleSettingsUpdateDto
{
    [Range(15, 240)] public int DefaultSlotDurationMinutes { get; set; } = 60;
    [Range(1, 365)] public int AdvanceBookingDays { get; set; } = 30;
    [Range(0, 10080)] public int MinNoticeMinutes { get; set; } = 60;
}
