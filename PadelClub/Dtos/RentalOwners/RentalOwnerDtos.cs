using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public sealed class RentalOwnerApplyDto
{
    [Required, MaxLength(200)] public string BusinessName { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }
    [Required, MaxLength(20)] public string ContactNumber { get; set; } = null!;
}

public sealed class RentalOwnerUpdateDto
{
    [Required, MaxLength(200)] public string BusinessName { get; set; } = null!;
    [MaxLength(2000)] public string? Description { get; set; }
    [Required, MaxLength(20)] public string ContactNumber { get; set; } = null!;
}

public record RentalOwnerDto(int Id, int UserId, string BusinessName, string? Description, string ContactNumber,
    bool IsVerified, int? ClubId, string? ClubName, ClubStatus? ClubStatus);

public record RentalOwnerAdminDto(int Id, int UserId, string OwnerName, string Mobile, string BusinessName,
    string ContactNumber, bool IsVerified);

public record RentalOwnerDashboardDto(int? ClubId, string? ClubName, ClubStatus? ClubStatus, int CourtsCount,
    int TodayBookings, int Next7DaysBookings, int PendingPayments, decimal MonthRevenue, decimal MonthCommission,
    decimal MonthNet, double AverageRating, int RatingCount, int ActiveMatchesAtClub, int UpcomingTournaments);
