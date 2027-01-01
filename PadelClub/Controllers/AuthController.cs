using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PadelClub.Common;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using PadelClub.Data;
using PadelClub.Services;
using UserEntity = PadelClub.Entities.User;

namespace PadelClub.Controllers;

[Route("api/auth")]
public class AuthController : ApiControllerBase
{
    private static readonly TimeSpan TicketLifetime =
        TimeSpan.FromMinutes(5);

    private readonly TokenService _tokens;
    private readonly PasswordService _passwords;
    private readonly IDistributedCache _cache;
    private readonly IFileManager _fileManager;

    public AuthController(
        AppDbContext db,
        TokenService tokens,
        PasswordService passwords,
        IDistributedCache cache,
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
            CreatedAt = DateTime.UtcNow,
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
        catch (Exception ex)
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

            // رقابت دو ثبت‌نام هم‌زمان با یک شماره: ایندکس یکتا برنده را تعیین می‌کند
            if (ex is DbUpdateException dbError && DatabaseErrors.IsDuplicateMobile(dbError))
                return Error(409, "MOBILE_EXISTS", "این شماره قبلاً ثبت‌نام کرده است");

            if (ex is ArgumentException)
                return Error(400, "INVALID_IMAGE", "فایل تصویر ارسالی معتبر نیست");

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

        var avatarUrl = await AvatarUrlForUserAsync(user.Id, ct);

        if (role is null)
        {
            var ticket = Convert.ToBase64String(
                RandomNumberGenerator.GetBytes(32)
            )
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

            await _cache.SetStringAsync(
                TicketKey(ticket),
                user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TicketLifetime },
                ct
            );

            return new LoginResponse(
                true, ticket, null, null, null, roles, avatarUrl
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
            roles,
            avatarUrl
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

        var rawUserId = await _cache.GetStringAsync(key, ct);
        if (!int.TryParse(rawUserId, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var userId))
            return Error(401, "TICKET_INVALID",
                "مهلت انتخاب نقش تمام شده؛ دوباره وارد شوید");

        await _cache.RemoveAsync(key, ct);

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
            roles,
            await AvatarUrlForUserAsync(user.Id, ct)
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
            roles,
            await AvatarUrlForUserAsync(uid, ct)
        );
    }

    // ---------- Logout All ----------

    // با افزایش TokenVersion همه‌ی توکن‌های صادرشده بی‌اعتبار می‌شوند
    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(
        CancellationToken ct)
    {
        var uid = CurrentUserId;

        var affected = await Db.Users
            .Where(u => u.Id == uid)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TokenVersion, u => u.TokenVersion + 1), ct);

        if (affected > 0)
            _cache.Remove(ActiveUserCache.Key(uid));

        return NoContent();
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
        _cache.Remove(ActiveUserCache.Key(user.Id));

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
            await GetRolesAsync(uid, ct),
            await AvatarUrlForUserAsync(uid, ct)
        );
    }

    // ---------- Helpers ----------

    private async Task<string?> AvatarUrlForUserAsync(int userId, CancellationToken ct)
    {
        var row = await Db.PlayerProfiles.AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => new { p.AvatarUrl, p.AvatarUpdatedAt })
            .FirstOrDefaultAsync(ct);
        return row is null ? null : AvatarUrls.Versioned(row.AvatarUrl, row.AvatarUpdatedAt);
    }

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

