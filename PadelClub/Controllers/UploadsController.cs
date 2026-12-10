using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace PadelClub.Controllers;

// آپلود عکس: فایل خام می‌آید، سرور آن را به WebP کم‌حجم تبدیل می‌کند و فقط آدرس نهایی را برمی‌گرداند
[Route("api/uploads")]
[EnableRateLimiting("upload")]
public class UploadsController(IFileManager files) : AppControllerBase
{
    // نوع آپلود → پوشه و نقش لازم؛ هر نقش فقط برای کار خودش آپلود می‌کند
    private static readonly Dictionary<string, (string Folder, string[]? Roles)> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["avatar"] = ("Profiles", null),
        ["listing"] = ("Listings", null),
        ["club"] = ("Clubs", [AppRoles.ClubOwner, AppRoles.Admin, AppRoles.SuperAdmin]),
        ["court"] = ("Courts", [AppRoles.ClubOwner, AppRoles.Admin, AppRoles.SuperAdmin]),
        ["product"] = ("Products", [AppRoles.ClubOwner, AppRoles.Staff, AppRoles.Admin, AppRoles.SuperAdmin]),
    };

    [HttpPost("{kind}")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<UploadResultDto>> Upload(string kind, IFormFile file)
    {
        if (!Kinds.TryGetValue(kind, out var rule))
            return Error(400, "INVALID_UPLOAD_KIND", "نوع آپلود معتبر نیست");

        if (rule.Roles is not null && !rule.Roles.Any(User.IsInRole))
            return Error(403, "FORBIDDEN", "اجازه‌ی آپلود این نوع عکس را ندارید");

        try
        {
            var url = await files.UploadAsync(file, rule.Folder);
            return new UploadResultDto(url);
        }
        catch (ArgumentException)
        {
            return Error(400, "INVALID_IMAGE", "فایل عکس معتبر نیست؛ فقط JPG، PNG یا WebP تا ۵ مگابایت");
        }
    }
}
