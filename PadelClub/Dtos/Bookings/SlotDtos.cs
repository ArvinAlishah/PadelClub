namespace PadelClub.Dtos;

public record SlotDto(DateTime StartTime, DateTime EndTime, decimal Price, bool Available);
public record CourtInfo(int Id, int ClubId, string Name, decimal HourlyRate, decimal MinimumBookingPayment);
