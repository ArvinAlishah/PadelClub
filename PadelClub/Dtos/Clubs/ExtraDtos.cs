using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record ExtraDto(
    int Id,
    string Name,
    string? Description,
    int PricingType,
    decimal Price,
    bool IsActive);

public sealed class ExtraUpsertDto
{
    [Required(ErrorMessage = "نام خدمت را وارد کنید"), MaxLength(200)]
    public string Name { get; set; } = null!;

    [MaxLength(2000)]
    public string? Description { get; set; }

    public int PricingType { get; set; } = 1;

    [Range(0, 100_000_000, ErrorMessage = "قیمت معتبر نیست")]
    public decimal Price { get; set; }
}
