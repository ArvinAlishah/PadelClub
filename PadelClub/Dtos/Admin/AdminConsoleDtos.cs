using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public sealed class ReasonDto
{
    [MaxLength(1000)]
    public string? Reason { get; set; }
}

public record AdminDashboardDto(
    int UsersTotal,
    int UsersActive,
    int UsersActive30d,
    int ClubsApproved,
    int ClubsPending,
    int ClubsSuspended,
    int BookingsToday,
    int Bookings30d,
    decimal Revenue30d,
    int MatchesOpen,
    int MatchesCompleted30d,
    int CoachesPending,
    int ListingsPending,
    int WithdrawalsPending);

public record AdminClubRowDto(
    int Id,
    string Name,
    string CityName,
    int Status,
    bool IsActive,
    int CourtsCount,
    string OwnerName);

public record AdminCourtRowDto(
    int Id,
    int ClubId,
    string ClubName,
    string CityName,
    string Name,
    int SportId,
    string SportName,
    bool IsIndoor,
    decimal HourlyRate,
    decimal MinimumBookingPayment,
    bool IsActive,
    int UpcomingBookings);

public record AdminBookingRowDto(
    int Id,
    string ClubName,
    string CourtName,
    DateTime StartTime,
    string BookerName,
    string BookerMobile,
    decimal TotalPrice,
    int Status,
    int PaymentMode,
    DateTime CreatedAt);

public record AdminPaymentDto(
    int Id,
    decimal Amount,
    string? Gateway,
    string? TrackingCode,
    int Status,
    DateTime CreatedAt,
    DateTime? PaidAt);

public record AdminBookingDetailDto(
    AdminBookingRowDto Row,
    decimal MinimumRequiredPayment,
    DateTime? HoldExpiresAt,
    DateTime? ConfirmedAt,
    int? MatchId,
    List<AdminPaymentDto> Payments);

public record AdminMatchRowDto(
    int Id,
    string? Title,
    string CreatorName,
    int Status,
    bool IsActive,
    int AcceptedCount,
    int MaxPlayers,
    bool HasResult,
    DateTime? StartAt,
    string? ClubName);

public record AdminParticipantDto(
    int PlayerProfileId,
    string Name,
    int Status,
    decimal? ShareAmount);

public record AdminMatchResultPlayerDto(
    int PlayerProfileId,
    string Name,
    int Team,
    bool IsWinner);

public record AdminMatchResultSetDto(int TeamA, int TeamB);

public record AdminMatchResultDto(
    int MatchId,
    int WinnerTeam,
    DateTime RecordedAt,
    List<AdminMatchResultPlayerDto> Players,
    List<AdminMatchResultSetDto> Sets);

public record AdminMatchDetailDto(
    AdminMatchRowDto Row,
    List<AdminParticipantDto> Participants,
    AdminMatchResultDto? Result,
    bool ResultVoided);

public record AdminCoachRowDto(
    int Id,
    int UserId,
    string Name,
    string Mobile,
    string Specialization,
    int ExperienceYears,
    decimal HourlyRate,
    bool IsVerified,
    bool IsActive,
    int TotalStudents,
    double AverageRating);

public record AuditLogDto(
    int Id,
    int? UserId,
    string? UserName,
    string Action,
    string EntityType,
    string? EntityId,
    string? OldValuesJson,
    string? NewValuesJson,
    string? IpAddress,
    DateTime CreatedAt);

public record AdminPendingActionDto(
    string Key,
    string Title,
    string Description,
    int Count,
    string Priority,
    string Href,
    DateTime? OldestAt);

public record AdminUserKpisDto(int Total, int Active, int NewInPeriod);

public record AdminClubKpisDto(int Total, int Approved, int Pending, int Suspended);

public record AdminBookingKpisDto(int Today, int InPeriod, int CancelledInPeriod);

public record AdminFinanceKpisDto(
    decimal BookingRevenue,
    int OrdersCount,
    decimal OrdersRevenue,
    int WithdrawalRequestsInPeriod,
    int PendingWithdrawalsCount,
    decimal PendingWithdrawalsAmount,
    int FailedWithdrawalsCount);

public record AdminMatchKpisDto(int Active, int Completed);

public record AdminTournamentKpisDto(int Active, int Completed);

public record AdminTrendPointDto(
    DateOnly Date,
    int NewUsers,
    int Bookings,
    decimal BookingRevenue);

public record AdminRecentActivityDto(
    string Id,
    string Kind,
    string Title,
    string Subtitle,
    string Status,
    string StatusLabel,
    DateTime OccurredAt,
    string Href);

public record AdminDashboardOverviewDto(
    DateTime LastUpdatedAt,
    int PeriodDays,
    IReadOnlyList<AdminPendingActionDto> PendingActions,
    AdminUserKpisDto Users,
    AdminClubKpisDto Clubs,
    AdminBookingKpisDto Bookings,
    AdminFinanceKpisDto Finance,
    AdminMatchKpisDto Matches,
    AdminTournamentKpisDto Tournaments,
    IReadOnlyList<AdminTrendPointDto> Trends,
    IReadOnlyList<AdminRecentActivityDto> RecentActivities);
