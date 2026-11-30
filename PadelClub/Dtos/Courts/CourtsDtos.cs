using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record CourtDto(int Id, int ClubId, string Name, string? Description, decimal HourlyRate,
    decimal MinimumBookingPayment, List<string> Features, double AverageRating, int RatingCount,
    List<ClubImageDto> Images);

public sealed class CourtUpsertDto
{
    [Required, MaxLength(200)] public string Name { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }
    [Range(1, 1_000_000_000)] public decimal HourlyRate { get; set; }
    [Range(0, 1_000_000_000)] public decimal MinimumBookingPayment { get; set; }
    public List<string>? Features { get; set; }
    public List<string>? ImageUrls { get; set; }
}
