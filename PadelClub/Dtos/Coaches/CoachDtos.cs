using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record CoachCardDto(
    int Id,
    string Name,
    string? AvatarUrl,
    string Specialization,
    int ExperienceYears,
    decimal HourlyRate,
    double AverageRating,
    int ReviewCount,
    int TotalStudents,
    string? CityName);

public record CoachSlotDto(int Id, DateTime StartAt, DateTime EndAt);

public record CoachReviewDto(
    string PlayerName,
    string? PlayerAvatarUrl,
    int Rating,
    string? Comment);

public record CoachDetailDto(
    CoachCardDto Card,
    string? Biography,
    bool IsStudent,
    List<CoachSlotDto> Slots,
    List<CoachReviewDto> Reviews);

public record CoachMeDto(
    int Id,
    int ExperienceYears,
    string Specialization,
    string? Biography,
    decimal HourlyRate,
    bool IsVerified,
    bool IsActive,
    int TotalStudents,
    double AverageRating,
    List<CoachSlotDto> Slots);

public record CoachStudentDto(
    int PlayerProfileId,
    string Name,
    string? AvatarUrl,
    int TotalPracticeHours,
    DateTime EnrollmentDate);

public sealed class CoachMeUpsertDto
{
    [Range(0, 60, ErrorMessage = "سابقه باید بین ۰ تا ۶۰ سال باشد")]
    public int ExperienceYears { get; set; }

    [Required(ErrorMessage = "تخصص را وارد کنید"), MaxLength(200)]
    public string Specialization { get; set; } = null!;

    [MaxLength(2000)]
    public string? Biography { get; set; }

    [Range(0, 100_000_000, ErrorMessage = "نرخ ساعتی معتبر نیست")]
    public decimal HourlyRate { get; set; }
}

public sealed class CoachSlotUpsertDto
{
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
}

public sealed class CoachReviewCreateDto
{
    [Range(1, 5, ErrorMessage = "امتیاز باید بین ۱ تا ۵ باشد")]
    public int Rating { get; set; }

    [MaxLength(2000)]
    public string? Comment { get; set; }
}
