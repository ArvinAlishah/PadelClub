using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Entities.Identity;
using PadelClub.Enums;

namespace PadelClub.Api;

// باید با رکوردهای seed جدول Role یکی باشد
public static class AppRoles
{
    public const string Player = "Player";
    public const string Coach = "Coach";
    public const string ClubOwner = "ClubOwner";
    public const string Staff = "Staff";
    public const string Admin = "Admin";
    public const string SuperAdmin = "SuperAdmin";
}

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

public record ApiError(string Code, string Message);

public record PagedResult<T>(List<T> Items, int Total, int Page, int PageSize);

public static class Paging
{
    public static (int page, int size) Normalize(int page, int size)
        => (page < 1 ? 1 : page, size < 1 ? 20 : size > 100 ? 100 : size);
}

// در هر درخواست چک می‌کند کاربر هنوز فعال است و TokenVersion توکن با دیتابیس برابر است
// ثبت: builder.Services.AddControllers(o => o.Filters.Add<ActiveUserFilter>());
public class ActiveUserFilter : IAsyncAuthorizationFilter
{
    private readonly AppDbContext _db;
    public ActiveUserFilter(AppDbContext db) => _db = db;

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var principal = context.HttpContext.User;
        if (principal.Identity?.IsAuthenticated != true) return;

        var userId = principal.GetUserId();
        var version = principal.GetTokenVersion();
        if (userId is null || version is null)
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        var id = userId.Value;
        var v = version.Value;
        var ok = await _db.Users.AsNoTracking()
            .AnyAsync(u => u.Id == id && u.IsActive && u.TokenVersion == v, context.HttpContext.RequestAborted);
        if (!ok) context.Result = new UnauthorizedResult();
    }
}

// تغییر همزمان کیف پول/موجودی (RowVersion) را به پاسخ 409 تبدیل می‌کند؛ کلاینت می‌تواند دوباره تلاش کند
// ثبت: builder.Services.AddControllers(o => o.Filters.Add<ConcurrencyExceptionFilter>());
public class ConcurrencyExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not DbUpdateConcurrencyException) return;
        context.Result = new ObjectResult(new ApiError("CONCURRENT_UPDATE", "همزمان با شما تغییری انجام شد؛ دوباره تلاش کنید"))
        { StatusCode = 409 };
        context.ExceptionHandled = true;
    }
}

[ApiController]
[Authorize]
public abstract class ApiControllerBase : ControllerBase
{
    protected readonly AppDbContext Db;
    protected ApiControllerBase(AppDbContext db) => Db = db;

    protected int CurrentUserId => User.GetUserId() ?? throw new UnauthorizedAccessException();
    protected bool IsAdmin => User.IsAdmin();

    protected ObjectResult Error(int status, string code, string message)
        => StatusCode(status, new ApiError(code, message));

    // پروفایل بازیکن هنگام اولین استفاده ساخته می‌شود
    protected async Task<int> GetOrCreateMyProfileIdAsync(CancellationToken ct)
    {
        var uid = CurrentUserId;
        var id = await Db.PlayerProfiles.Where(p => p.UserId == uid)
            .Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (id is not null) return id.Value;

        var profile = new PlayerProfile { UserId = uid, Status = PlayerStatusEnum.Online };
        Db.PlayerProfiles.Add(profile);
        await Db.SaveChangesAsync(ct);
        return profile.Id;
    }
}
