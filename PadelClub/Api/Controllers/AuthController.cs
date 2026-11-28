
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PadelClub.Api;
using PadelClub.Data;
using PadelClub.Enums;
using PadelClub.Services;
using PadelPlatform.Domain.Entities.Identity;
using UserEntity = PadelPlatform.Domain.Entities.Identity.User;

namespace PadelClub.Controllers;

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
    List<string> Roles
);

[Route("api/auth")]
public class AuthController : ApiControllerBase
{
    private static readonly TimeSpan TicketLifetime =
        TimeSpan.FromMinutes(5);

    private readonly TokenService _tokens;
    private readonly PasswordService _passwords;
    private readonly IMemoryCache _cache;
    private readonly IFileManager _fileManager;

    public AuthController(
        AppDbContext db,
        TokenService tokens,
        PasswordService passwords,
        IMemoryCache cache,
        IFileManager fileManager) : base(db)
    {
        _tokens = tokens;
        _passwords = passwords;
        _cache = cache;
        _fileManager = fileManager;
    }

    // ---------- Register ----------

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<LoginResponse>> Register(
        [FromForm] RegisterDto dto,
        CancellationToken ct)
    {
        var mobile = dto.Mobile.Trim();

        if (await Db.Users.AnyAsync(u => u.Mobile == mobile, ct))
            return Error(409, "MOBILE_EXISTS",
                "این شماره قبلاً ثبت‌نام کرده است");

        var city = await Db.Cities
            .AsNoTracking()
            .Where(c => c.Id == dto.CityId && c.IsActive)
            .Select(c => new { c.Id, c.ProvinceId })
            .FirstOrDefaultAsync(ct);

        if (city is null)
            return Error(400, "INVALID_CITY", "شهر معتبر نیست");

        // حداکثر سه عکس
        if (dto.Images?.Count > 3)
            return Error(400, "MAX_IMAGES",
                "حداکثر ۳ تصویر مجاز است");

        var playerRoleId = await Db.Roles
            .Where(r => r.DisplayName == AppRoles.Player)
            .Select(r => r.Id)
            .FirstAsync(ct);

        var user = new UserEntity
        {
            Mobile = mobile,
            PasswordHash = _passwords.Hash(dto.Password),
            Name = dto.Name.Trim(),
            LastName = dto.LastName.Trim(),
            Gender = dto.Gender,
            CityId = city.Id,
            ProvinceId = city.ProvinceId,
            LastLoginAt = DateTime.UtcNow
        };

        var profile = new PlayerProfile
        {
            User = user,
            Status = PlayerStatusEnum.Offline
        };

        var uploadedImages = new List<string>();

        try
        {
            // آپلود تصاویر
            if (dto.Images is not null)
            {
                foreach (var image in dto.Images)
                {
                    var imageUrl = await _fileManager.UploadAsync(
                        image,
                        "Profiles"
                    );

                    uploadedImages.Add(imageUrl);
                }
            }

            profile.ProfileImage = uploadedImages;

            Db.Users.Add(user);

            Db.UserRoles.Add(new UserRoleEntity
            {
                User = user,
                RoleId = playerRoleId
            });

            Db.PlayerProfiles.Add(profile);

            await Db.SaveChangesAsync(ct);
        }
        catch
        {
            // در صورت شکست ثبت‌نام، تصاویر آپلودشده حذف شوند
            foreach (var imageUrl in uploadedImages)
            {
                try
                {
                    await _fileManager.DeleteAsync(imageUrl);
                }
                catch
                {
                    // خطای پاک‌سازی نباید خطای اصلی را مخفی کند
                }
            }

            throw;
        }

        var token = _tokens.Create(
            user.Id,
            user.TokenVersion,
            AppRoles.Player
        );

        return new LoginResponse(
            false,
            null,
            token.AccessToken,
            token.ExpiresAt,
            AppRoles.Player,
            new List<string> { AppRoles.Player }
        );
    }

    // ---------- Login ----------

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<LoginResponse>> Login(
        LoginDto dto,
        CancellationToken ct)
    {
        var mobile = dto.Mobile.Trim();

        var user = await Db.Users
            .FirstOrDefaultAsync(u => u.Mobile == mobile, ct);

        var (ok, rehash) = _passwords.Verify(
            user?.PasswordHash,
            dto.Password
        );

        if (user is null || !ok || !user.IsActive)
            return Error(401, "INVALID_CREDENTIALS",
                "شماره موبایل یا رمز عبور اشتباه است");

        var roles = await GetRolesAsync(user.Id, ct);

        if (roles.Count == 0)
            return Error(403, "NO_ROLE",
                "برای این حساب نقشی تعریف نشده است");

        if (rehash)
            user.PasswordHash = _passwords.Hash(dto.Password);

        string? role = null;

        if (!string.IsNullOrWhiteSpace(dto.Role))
        {
            role = roles.FirstOrDefault(r => r == dto.Role);

            if (role is null)
                return Error(403, "ROLE_NOT_ASSIGNED",
                    "این نقش برای شما تعریف نشده است");
        }
        else if (roles.Count == 1)
        {
            role = roles[0];
        }

        if (role is null)
        {
            var ticket = Convert.ToBase64String(
                RandomNumberGenerator.GetBytes(32)
            )
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

            _cache.Set(
                TicketKey(ticket),
                user.Id,
                TicketLifetime
            );

            return new LoginResponse(
                true, ticket, null, null, null, roles
            );
        }

        user.LastLoginAt = DateTime.UtcNow;

        await Db.SaveChangesAsync(ct);

        var token = _tokens.Create(
            user.Id,
            user.TokenVersion,
            role
        );

        return new LoginResponse(
            false,
            null,
            token.AccessToken,
            token.ExpiresAt,
            role,
            roles
        );
    }

    // ---------- Select Role ----------

    [HttpPost("select-role")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<LoginResponse>> SelectRole(
        SelectRoleDto dto,
        CancellationToken ct)
    {
        var key = TicketKey(dto.Ticket);

        if (!_cache.TryGetValue(key, out int userId))
            return Error(401, "TICKET_INVALID",
                "مهلت انتخاب نقش تمام شده؛ دوباره وارد شوید");

        _cache.Remove(key);

        var user = await Db.Users
            .FirstOrDefaultAsync(
                u => u.Id == userId && u.IsActive, ct
            );

        if (user is null)
            return Error(401, "TICKET_INVALID",
                "مهلت انتخاب نقش تمام شده؛ دوباره وارد شوید");

        var roles = await GetRolesAsync(userId, ct);

        var role = roles.FirstOrDefault(r => r == dto.Role);

        if (role is null)
            return Error(403, "ROLE_NOT_ASSIGNED",
                "این نقش برای شما تعریف نشده است");

        user.LastLoginAt = DateTime.UtcNow;

        await Db.SaveChangesAsync(ct);

        var token = _tokens.Create(
            user.Id,
            user.TokenVersion,
            role
        );

        return new LoginResponse(
            false,
            null,
            token.AccessToken,
            token.ExpiresAt,
            role,
            roles
        );
    }

    // ---------- My Roles ----------

    [HttpGet("roles")]
    public async Task<ActionResult<object>> MyRoles(
        CancellationToken ct)
    {
        var roles = await GetRolesAsync(CurrentUserId, ct);

        return new
        {
            currentRole = User.FindFirst(
                System.Security.Claims.ClaimTypes.Role
            )?.Value,
            roles
        };
    }

    // ---------- Switch Role ----------

    [HttpPost("switch-role")]
    public async Task<ActionResult<LoginResponse>> SwitchRole(
        SwitchRoleDto dto,
        CancellationToken ct)
    {
        var uid = CurrentUserId;

        var roles = await GetRolesAsync(uid, ct);

        var role = roles.FirstOrDefault(r => r == dto.Role);

        if (role is null)
            return Error(403, "ROLE_NOT_ASSIGNED",
                "این نقش برای شما تعریف نشده است");

        var version = await Db.Users
            .Where(u => u.Id == uid)
            .Select(u => u.TokenVersion)
            .FirstAsync(ct);

        var token = _tokens.Create(uid, version, role);

        return new LoginResponse(
            false,
            null,
            token.AccessToken,
            token.ExpiresAt,
            role,
            roles
        );
    }

    // ---------- Change Password ----------

    [HttpPost("change-password")]
    public async Task<ActionResult<LoginResponse>> ChangePassword(
        ChangePasswordDto dto,
        CancellationToken ct)
    {
        var uid = CurrentUserId;

        var user = await Db.Users
            .FirstAsync(u => u.Id == uid, ct);

        if (!_passwords.Verify(
            user.PasswordHash,
            dto.CurrentPassword
        ).Ok)
        {
            return Error(400, "WRONG_PASSWORD",
                "رمز فعلی اشتباه است");
        }

        user.PasswordHash = _passwords.Hash(dto.NewPassword);
        user.TokenVersion++;

        await Db.SaveChangesAsync(ct);

        var role = User.FindFirst(
            System.Security.Claims.ClaimTypes.Role
        )?.Value ?? AppRoles.Player;

        var token = _tokens.Create(
            user.Id,
            user.TokenVersion,
            role
        );

        return new LoginResponse(
            false,
            null,
            token.AccessToken,
            token.ExpiresAt,
            role,
            await GetRolesAsync(uid, ct)
        );
    }

    // ---------- Helpers ----------

    private Task<List<string>> GetRolesAsync(
        int userId,
        CancellationToken ct)
        => Db.UserRoles
            .AsNoTracking()
            .Where(r =>
                r.UserId == userId &&
                r.IsActive &&
                r.Role.IsActive)
            .Select(r => r.Role.DisplayName)
            .OrderBy(n => n)
            .ToListAsync(ct);

    private static string TicketKey(string ticket)
        => "login-ticket:" +
           Convert.ToHexString(
               SHA256.HashData(
                   Encoding.UTF8.GetBytes(ticket)
               )
           );
}

public sealed class ChangePasswordDto
{
    [Required]
    public string CurrentPassword { get; set; } = null!;

    [Required, MinLength(8), MaxLength(100)]
    public string NewPassword { get; set; } = null!;
}
