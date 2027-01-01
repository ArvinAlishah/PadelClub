using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record CourtDto(int Id, int ClubId, string Name, string? Description, decimal HourlyRate,
    decimal MinimumBookingPayment, List<string> Features, double AverageRating, int RatingCount,
    List<ClubImageDto> Images, int SportId, string SportName, bool IsIndoor,
    string? SurfaceType = null, bool HasLighting = false, string? RulesNotes = null);

public sealed class CourtUpsertDto
{
    [Required, MaxLength(200)] public string Name { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }
    [Range(1, 1_000_000_000)] public decimal HourlyRate { get; set; }
    [Range(0, 1_000_000_000)] public decimal MinimumBookingPayment { get; set; }
    public List<string>? Features { get; set; }
    public List<string>? ImageUrls { get; set; }
    [Range(1, int.MaxValue)] public int SportId { get; set; } = 1;
    public bool IsIndoor { get; set; }
    [MaxLength(100)] public string? SurfaceType { get; set; }
    public bool HasLighting { get; set; }
    [MaxLength(2000)] public string? RulesNotes { get; set; }
}
