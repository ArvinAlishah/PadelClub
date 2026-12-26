using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Common;

// وضعیت نشست از دیتابیس خوانده می‌شود تا نمونه‌های مختلف API تصمیم متفاوت نگیرند.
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

        var state = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId.Value)
            .Select(user => new { user.TokenVersion, user.IsActive })
            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

        if (state is null || !state.IsActive || state.TokenVersion != version.Value)
            context.Result = new UnauthorizedResult();
    }
}
