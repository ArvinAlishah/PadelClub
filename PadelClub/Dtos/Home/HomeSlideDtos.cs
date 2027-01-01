using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record HomeSlideDto(
    int Id,
    string Title,
    string? Subtitle,
    string ImageUrl,
    string? LinkUrl,
    string? ButtonText);

public record AdminHomeSlideDto(
    int Id,
    string Title,
    string? Subtitle,
    string ImageUrl,
    string? LinkUrl,
    string? ButtonText,
    int DisplayOrder,
    bool IsActive,
    DateTime? StartsAt,
    DateTime? EndsAt);

public sealed class HomeSlideUpsertDto
{
    [Required(ErrorMessage = "عنوان اسلاید را وارد کنید"), MaxLength(200)]
    public string Title { get; set; } = null!;

    [MaxLength(500)]
    public string? Subtitle { get; set; }

    [Required(ErrorMessage = "تصویر اسلاید را انتخاب کنید"), MaxLength(1000)]
    public string ImageUrl { get; set; } = null!;

    [MaxLength(1000)]
    public string? LinkUrl { get; set; }

    [MaxLength(100)]
    public string? ButtonText { get; set; }

    public int DisplayOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime? StartsAt { get; set; }

    public DateTime? EndsAt { get; set; }
}
