using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PadelClub.Common;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/uploads")]
public class UploadsController : AppControllerBase
{
    // kindهای مجاز → پوشه‌ی مقصد؛ هر kind نقشِ مجاز خودش را دارد
    private static readonly Dictionary<string, (string Folder, string[] Roles)> Kinds =
        new(StringComparer.Ordinal)
        {
            ["avatar"] = ("Profiles", Array.Empty<string>()),
            ["club"] = ("Clubs", [AppRoles.ClubOwner, AppRoles.Admin, AppRoles.SuperAdmin]),
            ["court"] = ("Courts", [AppRoles.ClubOwner, AppRoles.Admin, AppRoles.SuperAdmin]),
            ["listing"] = ("Listings", Array.Empty<string>()),
            ["product"] = ("Products", [AppRoles.ClubOwner, AppRoles.Admin, AppRoles.SuperAdmin]),
            ["slide"] = ("Slides", [AppRoles.Admin, AppRoles.SuperAdmin]),
            ["tournament"] = ("TournamentBanners", [AppRoles.ClubOwner, AppRoles.Admin, AppRoles.SuperAdmin]),
        };

    private readonly IFileManager _files;

    public UploadsController(IFileManager files) => _files = files;

    [HttpPost("icon")]
    [Authorize(Policy = Policies.AdminOnly)]
    [EnableRateLimiting("auth")]
    [RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> UploadIcon(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return Error(400, "INVALID_UPLOAD", "فایلی انتخاب نشده است");

        try
        {
            var url = await _files.SaveIconAsync(file, ct);
            return Ok(new { url, iconUrl = url });
        }
        catch (ArgumentException e)
        {
            return Error(400, "INVALID_ICON", e.Message);
        }
    }

    [HttpPost("{kind}")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Upload(
        [FromRoute] string kind,
        IFormFile file,
        CancellationToken ct)
    {
        if (!Kinds.TryGetValue(kind, out var rule))
            return Error(400, "INVALID_KIND", "نوع آپلود معتبر نیست");

        // نقش‌های خالی یعنی هر کاربر وارد شده
        if (rule.Roles.Length > 0 && !rule.Roles.Any(User.IsInRole))
            return Error(403, "FORBIDDEN", "اجازه‌ی این آپلود را ندارید");

        if (file is null || file.Length == 0)
            return Error(400, "INVALID_UPLOAD", "فایلی انتخاب نشده است");

        try
        {
            var url = await _files.UploadAsync(file, rule.Folder);
            return Ok(new { url });
        }
        catch (ArgumentException e)
        {
            return Error(400, "INVALID_IMAGE", e.Message);
        }
    }
}
