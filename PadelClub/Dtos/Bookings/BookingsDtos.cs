using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Dtos;

public record BookingExtraDto(string Name, int Quantity, decimal TotalPrice);

public record BookingDto(int Id, int CourtId, string CourtName, int ClubId, string ClubName, DateTime StartTime,
    DateTime EndTime, BookingPaymentMode PaymentMode, CourtBookingStatus Status, decimal TotalPrice,
    decimal MinimumRequiredPayment, decimal PaidByBooker, DateTime HoldExpiresAt, DateTime? ConfirmedAt, int? MatchId,
    string BookerName, List<BookingExtraDto> Extras);
