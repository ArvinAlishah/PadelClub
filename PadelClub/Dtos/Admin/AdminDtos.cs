using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record UserAdminDto(int Id, string Mobile, string Name, string LastName, bool IsActive, List<string> Roles);

public sealed class RoleAssignDto
{
    [Required] public string Role { get; set; } = null!;
}

// مدیریت نقش‌ها؛ هر تغییر TokenVersion را زیاد می‌کند تا توکن‌های قبلی فوراً باطل شوند

// ---------- پنل تخصصی ادمین ----------

// هر اقدام مخرب ادمین دلیل می‌خواهد و در AuditLog ثبت می‌شود
public sealed class AdminReasonDto
{
    [Required, MaxLength(500)] public string Reason { get; set; } = null!;
}

public record AdminDashboardDto(
    int UsersTotal, int UsersActive, int UsersActive30d,
    int ClubsApproved, int ClubsPending, int ClubsSuspended,
    int BookingsToday, int Bookings30d, decimal Revenue30d,
    int MatchesOpen, int MatchesCompleted30d,
    int CoachesPending, int ListingsPending, int WithdrawalsPending);

public record AdminBookingRowDto(
    int Id, string ClubName, string CourtName, DateTime StartTime, string BookerName, string BookerMobile,
    decimal TotalPrice, CourtBookingStatus Status, BookingPaymentMode PaymentMode, DateTime CreatedAt);

public record AdminPaymentDto(int Id, decimal Amount, string? Gateway, string? TrackingCode, PaymentStatus Status, DateTime CreatedAt, DateTime? PaidAt);

public record AdminBookingDetailDto(
    AdminBookingRowDto Row, decimal MinimumRequiredPayment, DateTime? HoldExpiresAt, DateTime? ConfirmedAt,
    int? MatchId, List<AdminPaymentDto> Payments);

public record AdminMatchRowDto(
    int Id, string? Title, string CreatorName, MatchStatus Status, bool IsActive, int AcceptedCount, int MaxPlayers,
    bool HasResult, DateTime? StartAt, string? ClubName);

public record AdminParticipantDto(int PlayerProfileId, string Name, MatchParticipantStatus Status, decimal? ShareAmount);

public record AdminMatchDetailDto(
    AdminMatchRowDto Row, List<AdminParticipantDto> Participants, PlayedMatchResultDto? Result, bool ResultVoided);

public record AdminCoachRowDto(
    int Id, int UserId, string Name, string Mobile, string Specialization, int ExperienceYears, decimal HourlyRate,
    bool IsVerified, bool IsActive, int TotalStudents, double AverageRating);

public record AdminClubRowDto(int Id, string Name, string CityName, ClubStatus Status, bool IsActive, int CourtsCount, string OwnerName);

public record AdminCourtRowDto(int Id, int ClubId, string ClubName, string Name, decimal HourlyRate, bool IsActive);

public record AuditLogDto(
    int Id, int? UserId, string? UserName, string Action, string EntityType, string? EntityId,
    string? OldValuesJson, string? NewValuesJson, string? IpAddress, DateTime CreatedAt);

public record AdminUserOverviewDto(
    int Id, string Mobile, string Name, string LastName, string? Email, bool IsActive, DateTime? LastLoginAt,
    List<string> Roles, int Bookings, PlayerStatsDto? Stats, bool IsCoach);
