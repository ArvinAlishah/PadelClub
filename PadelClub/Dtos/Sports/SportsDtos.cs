using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record SportDto(int Id, string Name, string Slug, string? IconUrl, int DisplayOrder, int CourtsCount);

public record AdminSportRowDto(int Id, string Name, string Slug, string? IconUrl, int DisplayOrder,
    bool IsActive, int CourtsCount);

public sealed class SportUpsertDto
{
    [Required, MaxLength(100)] public string Name { get; set; } = null!;
    [Required, MaxLength(60)] public string Slug { get; set; } = null!;
    [MaxLength(500)] public string? IconUrl { get; set; }
    [Range(0, 1000)] public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
