using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record CoachCardDto(
    int Id, string Name, string? AvatarUrl, string Specialization, int ExperienceYears, decimal HourlyRate,
    double AverageRating, int ReviewCount, int TotalStudents, string? CityName);

public record CoachSlotDto(int Id, DateTime StartAt, DateTime EndAt);

public record CoachDetailDto(
    CoachCardDto Card, string? Biography, bool IsStudent, List<CoachSlotDto> Slots, List<ReviewDto> Reviews);

// پروفایل مربی خودِ کاربر؛ تا تأیید ادمین در لیست عمومی نمی‌آید
public record CoachMeDto(
    int Id, int ExperienceYears, string Specialization, string? Biography, decimal HourlyRate,
    bool IsVerified, bool IsActive, int TotalStudents, double AverageRating, List<CoachSlotDto> Slots);

public record CoachStudentDto(int PlayerProfileId, string Name, string? AvatarUrl, int TotalPracticeHours, DateTime EnrollmentDate);

public sealed class CoachUpsertDto
{
    [Range(0, 60)] public int ExperienceYears { get; set; }
    [Required, MaxLength(200)] public string Specialization { get; set; } = null!;
    [MaxLength(2000)] public string? Biography { get; set; }
    [Range(0, 100_000_000)] public decimal HourlyRate { get; set; }
}

public sealed class CoachSlotInputDto
{
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
}

public sealed class CoachReviewInputDto
{
    [Range(1, 5)] public int Rating { get; set; }
    [MaxLength(2000)] public string? Comment { get; set; }
}

public sealed class CoachSearchQuery
{
    public int? CityId { get; set; }
    [MaxLength(100)] public string? Q { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
