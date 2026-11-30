using System.Security.Claims;

namespace PadelClub.Common;

public static class ClaimsExtensions
{
    // شناسه کاربر همیشه از توکن خوانده می‌شود، نه از مسیر API
    public static int? GetUserId(this ClaimsPrincipal user)
        => int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static int? GetTokenVersion(this ClaimsPrincipal user)
        => int.TryParse(user.FindFirstValue("tv"), out var v) ? v : null;

    public static bool IsAdmin(this ClaimsPrincipal user)
        => user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.SuperAdmin);
}
