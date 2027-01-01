using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;

namespace PadelClub.Dtos;

public sealed class RegisterDto
{
    [Required, RegularExpression(@"^09\d{9}$", ErrorMessage = "شماره موبایل معتبر نیست")]
    public string Mobile { get; set; } = null!;

    [Required, MinLength(8), MaxLength(100)]
    public string Password { get; set; } = null!;

    [Required, MaxLength(100)]
    public string Name { get; set; } = null!;

    [Required, MaxLength(100)]
    public string LastName { get; set; } = null!;

    public GenderEnum Gender { get; set; }

    public int CityId { get; set; }

    public List<IFormFile>? Images { get; set; }
}

public sealed class LoginDto
{
    [Required]
    public string Mobile { get; set; } = null!;

    [Required]
    public string Password { get; set; } = null!;

    public string? Role { get; set; }
}

public sealed class SelectRoleDto
{
    [Required]
    public string Ticket { get; set; } = null!;

    [Required]
    public string Role { get; set; } = null!;
}

public sealed class SwitchRoleDto
{
    [Required]
    public string Role { get; set; } = null!;
}

public record LoginResponse(
    bool RequiresRoleSelection,
    string? Ticket,
    string? AccessToken,
    DateTime? ExpiresAt,
    string? Role,
    List<string> Roles,
    string? AvatarUrl = null
);


public sealed class ChangePasswordDto
{
    [Required]
    public string CurrentPassword { get; set; } = null!;

    [Required, MinLength(8), MaxLength(100)]
    public string NewPassword { get; set; } = null!;
}
