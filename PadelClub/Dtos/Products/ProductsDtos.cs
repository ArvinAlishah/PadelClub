using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record ProductDto(int Id, int? ClubId, string Name, string? Description, string? ImageUrl,
    ProductCategory Category, decimal Price, int StockQuantity);

public sealed class ProductSearchQuery
{
    public int? ClubId { get; set; }
    public ProductCategory? Category { get; set; }
    public string? Q { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class ProductUpsertDto
{
    [Required, MaxLength(200)] public string Name { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }
    [MaxLength(1000)] public string? ImageUrl { get; set; }
    public ProductCategory Category { get; set; }
    [Range(1, 1_000_000_000)] public decimal Price { get; set; }
    [Range(0, 100_000)] public int StockQuantity { get; set; }

    // فقط برای ادمین (خالی = محصول پلتفرم)؛ مالک باشگاه همیشه برای باشگاه خودش ثبت می‌کند
    public int? ClubId { get; set; }
}
