using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace PadelClub.Dtos;

public record ListingListItemDto(int Id, ListingType Type, string Title, decimal Price, bool IsNegotiable,
    int CityId, string CityName, string? MainImageUrl, DateTime? PublishedAt);

public record ListingDetailDto(int Id, ListingType Type, ListingStatus Status, string Title, string? Description,
    decimal Price, bool IsNegotiable, int CityId, string CityName, string? Address, double? Latitude,
    double? Longitude, decimal? AreaSquareMeters, int? CourtsCount, decimal? SharePercent,
    string SellerName, List<string> ImageUrls, DateTime? PublishedAt, DateTime? ExpiresAt);

public sealed class ListingSearchQuery
{
    public ListingType? Type { get; set; }
    public int? CityId { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public string? Q { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class ListingUpsertDto
{
    public ListingType Type { get; set; }
    [Required, MaxLength(200)] public string Title { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }
    [Range(1, 1_000_000_000_000)] public decimal Price { get; set; }
    public bool IsNegotiable { get; set; } = true;
    public int CityId { get; set; }
    [MaxLength(500)] public string? Address { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    [Range(1, 1_000_000)] public decimal? AreaSquareMeters { get; set; }
    [Range(1, 1000)] public int? CourtsCount { get; set; }
    [Range(0.01, 100)] public decimal? SharePercent { get; set; }
    public List<string> ImageUrls { get; set; } = new();
}

public sealed class ListingRejectDto
{
    [Required, MaxLength(1000)] public string Reason { get; set; } = null!;
}
