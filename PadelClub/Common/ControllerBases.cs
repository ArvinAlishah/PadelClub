using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Common;

// پایه‌ی کنترلرها: فقط ترجمه‌ی HTTP؛ هیچ منطقی اینجا نیست
[ApiController]
[Authorize]
public abstract class AppControllerBase : ControllerBase
{
    protected int CurrentUserId => User.GetUserId() ?? throw new UnauthorizedAccessException();

    // برای endpointهای عمومی که اگر کاربر وارد شده باشد شخصی‌سازی می‌شوند
    protected int? ViewerUserId => User.GetUserId();

    protected bool IsAdmin => User.IsAdmin();

    // خطا با قالب استاندارد ProblemDetails؛ کلاینت با فیلد code تصمیم می‌گیرد
    protected ObjectResult Error(int status, string code, string message)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = message,
            Type = $"https://padelclub.app/errors/{code.ToLowerInvariant().Replace('_', '-')}",
        };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        return StatusCode(status, problem);
    }

    protected ActionResult<T> Respond<T>(ServiceResult<T> result)
    {
        if (result.Ok) return result.Value!;
        return Error(result.Status, result.Code!, result.Message!);
    }

    protected IActionResult Respond(ServiceResult<bool> result)
    {
        if (result.Ok) return NoContent();
        return Error(result.Status, result.Code!, result.Message!);
    }
}

// برای کنترلرهای قدیمی که هنوز مستقیم از DbContext استفاده می‌کنند؛ در حال انتقال به سرویس‌ها
public abstract class ApiControllerBase : AppControllerBase
{
    protected readonly AppDbContext Db;
    protected ApiControllerBase(AppDbContext db) => Db = db;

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
