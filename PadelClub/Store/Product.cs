using System.ComponentModel.DataAnnotations;
using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// محصول فروشگاه لوازم (راکت، توپ و ...)
public class Product : BaseEntity
{
    // خالی = محصول پلتفرم
    public int? ClubId { get; set; }
    public Club? Club { get; set; }

    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public string? ImageUrl { get; set; }

    public ProductCategory Category { get; set; }

    public decimal Price { get; set; }
    public int StockQuantity { get; set; }

    // کنترل همزمانی موجودی هنگام کسر
    [Timestamp]
    public byte[] RowVersion { get; set; } = null!;
}
