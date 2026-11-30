using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Common;

// در هر درخواست چک می‌کند کاربر هنوز فعال است و TokenVersion توکن با دیتابیس برابر است
public class ActiveUserFilter(AppDbContext db) : IAsyncAuthorizationFilter
{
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
        var ok = await db.Users.AsNoTracking()
            .AnyAsync(u => u.Id == id && u.IsActive && u.TokenVersion == v, context.HttpContext.RequestAborted);
        if (!ok) context.Result = new UnauthorizedResult();
    }
}
