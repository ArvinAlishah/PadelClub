using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record FavoriteDto(int Id, string Type, int? ClubId, string? ClubName, int? CourtId, string? CourtName, DateTime CreatedAt);
