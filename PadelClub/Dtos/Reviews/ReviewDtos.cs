using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public sealed class SubmitReviewDto
{
    public string? TargetType { get; set; }
    public int TargetId { get; set; }
    public int Rating { get; set; }
    public string? Comment { get; set; }
    public string? AuthorName { get; set; }
    public string? Honeypot { get; set; }
}

public record SubmitReviewResponseDto(int Id, string Status, string Message);

public record PublicReviewDto(int Id, string AuthorName, string? AuthorAvatarUrl, int Rating, string? Comment, DateTimeOffset CreatedAt);

public record ReviewSummaryDto(double? AverageRating, int ReviewCount, Dictionary<string, int> Histogram);

public record ReviewListDto(int Total, int Page, int PageSize, double? AverageRating, int ReviewCount,
    Dictionary<string, int> Histogram, List<PublicReviewDto> Items);

public record AdminReviewDto(int Id, string TargetType, int TargetId, string TargetName, int? PlayerProfileId,
    string AuthorName, int Rating, string? Comment, string Status, DateTimeOffset CreatedAt);
