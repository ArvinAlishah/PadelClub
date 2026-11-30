using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record ProvinceDto(int Id, string Name);
public record CityDto(int Id, string Name, int ProvinceId);

public sealed class ProvinceUpsertDto
{
    [Required, MaxLength(200)] public string Name { get; set; } = null!;
}

public sealed class CityUpsertDto
{
    [Required, MaxLength(200)] public string Name { get; set; } = null!;
    public int ProvinceId { get; set; }
}
