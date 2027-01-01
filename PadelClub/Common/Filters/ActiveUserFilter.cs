using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Common;

// در هر درخواست چک می‌کند کاربر هنوز فعال است و TokenVersion توکن با دیتابیس برابر است
public class ActiveUserFilter(AppDbContext db, ActiveUserCache cache) : IAsyncAuthorizationFilter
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

        var state = cache.TryGet(id);
        if (state is null)
        {
            state = await db.Users.AsNoTracking()
                .Where(u => u.Id == id)
                .Select(u => new ActiveUserState(u.TokenVersion, u.IsActive))
                .FirstOrDefaultAsync(context.HttpContext.RequestAborted);
            if (state is not null)
                cache.Set(id, state);
        }

        if (state is null || !state.IsActive || state.TokenVersion != v)
            context.Result = new UnauthorizedResult();
    }
}
