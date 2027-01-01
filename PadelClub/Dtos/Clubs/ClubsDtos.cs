using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record ClubListItemDto(int Id, string Name, int CityId, string CityName, string? CoverImageUrl,
    double AverageRating, int RatingCount, int CourtsCount);

public record ClubImageDto(string ImageUrl, bool IsMain, int DisplayOrder);
public record CourtSummaryDto(int Id, string Name, decimal HourlyRate, List<string> Features,
    int SportId, string SportName, bool IsIndoor);

public record ClubDetailDto(int Id, string Name, string? Description, int EstablishmentYear, int CityId,
    string CityName, string? Address, string? PhoneNumber, double? Latitude, double? Longitude,
    double AverageRating, int RatingCount, ClubStatus Status,
    List<ClubImageDto> Images, List<CourtSummaryDto> Courts, List<string> Tags);

public sealed class ClubSearchQuery
{
    public int? CityId { get; set; }
    public int? SportId { get; set; }
    public string? Q { get; set; }
    public string? Tag { get; set; }
    public double? MinRating { get; set; }
    public string? Sort { get; set; }           // rating | name | newest
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class ClubUpsertDto
{
    [Required, MaxLength(200)] public string Name { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }
    [Range(1300, 1600)] public int EstablishmentYear { get; set; }
    public int CityId { get; set; }
    [MaxLength(500)] public string? Address { get; set; }
    [MaxLength(20)] public string? PhoneNumber { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    // اولین عکس = عکس اصلی (حداکثر ۱۴ عدد)
    public List<string>? ImageUrls { get; set; }

    // تگ‌های امکانات که مالک خودش اضافه می‌کند
    public List<string>? Tags { get; set; }
}

public sealed class ClubRejectDto
{
    [Required, MaxLength(1000)] public string Reason { get; set; } = null!;
}
