using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace PadelClub.Common;

// تغییر همزمان (RowVersion) را به پاسخ استاندارد ۴۰۹ تبدیل می‌کند؛ کلاینت می‌تواند دوباره تلاش کند
public class ConcurrencyExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not DbUpdateConcurrencyException) return;

        var problem = new ProblemDetails { Status = 409, Title = "همزمان با شما تغییری انجام شد؛ دوباره تلاش کنید" };
        problem.Extensions["code"] = "CONCURRENT_UPDATE";
        context.Result = new ObjectResult(problem) { StatusCode = 409 };
        context.ExceptionHandled = true;
    }
}
