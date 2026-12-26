using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record UserAdminDto(int Id, string Mobile, string Name, string LastName, bool IsActive, List<string> Roles);

public sealed class RoleAssignDto
{
    [Required] public string Role { get; set; } = null!;
}

// مدیریت نقش‌ها؛ هر تغییر TokenVersion را زیاد می‌کند تا توکن‌های قبلی فوراً باطل شوند
