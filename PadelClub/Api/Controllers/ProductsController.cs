using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Api;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Controllers;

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

[Route("api/products")]
public class ProductsController : ApiControllerBase
{
    public ProductsController(AppDbContext db) : base(db) { }

    [HttpGet, AllowAnonymous]
    public async Task<PagedResult<ProductDto>> Search([FromQuery] ProductSearchQuery q, CancellationToken ct)
    {
        var (page, size) = Paging.Normalize(q.Page, q.PageSize);
        var query = Db.Products.AsNoTracking().Where(p => p.IsActive);
        if (q.ClubId is int clubId) query = query.Where(p => p.ClubId == clubId);
        if (q.Category is ProductCategory cat) query = query.Where(p => p.Category == cat);
        if (!string.IsNullOrWhiteSpace(q.Q)) { var term = q.Q.Trim(); query = query.Where(p => p.Name.Contains(term)); }

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(p => p.Name).Skip((page - 1) * size).Take(size)
            .Select(p => new ProductDto(p.Id, p.ClubId, p.Name, p.Description, p.ImageUrl, p.Category, p.Price, p.StockQuantity))
            .ToListAsync(ct);
        return new PagedResult<ProductDto>(items, total, page, size);
    }

    [HttpGet("{id:int}"), AllowAnonymous]
    public async Task<ActionResult<ProductDto>> Get(int id, CancellationToken ct)
    {
        var dto = await Db.Products.AsNoTracking().Where(p => p.Id == id && p.IsActive)
            .Select(p => new ProductDto(p.Id, p.ClubId, p.Name, p.Description, p.ImageUrl, p.Category, p.Price, p.StockQuantity))
            .FirstOrDefaultAsync(ct);
        return dto is null ? NotFound() : dto;
    }

    [HttpPost, Authorize(Roles = "ClubOwner,Admin,SuperAdmin")]
    public async Task<ActionResult<ProductDto>> Create(ProductUpsertDto dto, CancellationToken ct)
    {
        int? clubId;
        if (IsAdmin) clubId = dto.ClubId;
        else
        {
            clubId = await MyClubIdAsync(ct);
            if (clubId is null) return Error(403, "NO_CLUB", "ابتدا باید باشگاه داشته باشید");
        }

        var product = new Product { ClubId = clubId };
        Apply(product, dto);
        Db.Products.Add(product);
        await Db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = product.Id }, ToDto(product));
    }

    [HttpPut("{id:int}"), Authorize(Roles = "ClubOwner,Admin,SuperAdmin")]
    public async Task<IActionResult> Update(int id, ProductUpsertDto dto, CancellationToken ct)
    {
        var product = await Db.Products.FirstOrDefaultAsync(p => p.Id == id && p.IsActive, ct);
        if (product is null) return NotFound();
        if (!await CanManageAsync(product, ct)) return Error(403, "FORBIDDEN", "این محصول متعلق به شما نیست");

        Apply(product, dto);
        try { await Db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Error(409, "CONCURRENT_UPDATE", "موجودی همزمان تغییر کرد؛ دوباره تلاش کنید"); }
        return NoContent();
    }

    [HttpDelete("{id:int}"), Authorize(Roles = "ClubOwner,Admin,SuperAdmin")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var product = await Db.Products.FirstOrDefaultAsync(p => p.Id == id && p.IsActive, ct);
        if (product is null) return NotFound();
        if (!await CanManageAsync(product, ct)) return Error(403, "FORBIDDEN", "این محصول متعلق به شما نیست");

        product.IsActive = false;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    private Task<int?> MyClubIdAsync(CancellationToken ct)
    {
        var uid = CurrentUserId;
        return Db.Clubs.Where(c => c.IsActive && c.RentalOwnerProfile.UserId == uid).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
    }

    private async Task<bool> CanManageAsync(Product product, CancellationToken ct)
        => IsAdmin || (product.ClubId is not null && product.ClubId == await MyClubIdAsync(ct));

    private static void Apply(Product p, ProductUpsertDto dto)
    {
        p.Name = dto.Name.Trim();
        p.Description = dto.Description;
        p.ImageUrl = dto.ImageUrl;
        p.Category = dto.Category;
        p.Price = dto.Price;
        p.StockQuantity = dto.StockQuantity;
    }

    private static ProductDto ToDto(Product p)
        => new(p.Id, p.ClubId, p.Name, p.Description, p.ImageUrl, p.Category, p.Price, p.StockQuantity);
}
