namespace PadelClub.Common;

public record ServiceResult<T>(T? Value, int Status = 200, string? Code = null, string? Message = null)
{
    public bool Ok => Code is null;
    public static ServiceResult<T> Success(T value) => new(value);
    public static ServiceResult<T> Fail(int status, string code, string message) => new(default, status, code, message);
}

public static class ServiceResult
{
    public static ServiceResult<bool> Done() => ServiceResult<bool>.Success(true);
    public static ServiceResult<bool> Fail(int status, string code, string message) => ServiceResult<bool>.Fail(status, code, message);

    // تبدیل خطای یک نتیجه‌ی تایپ‌دار به خطای ساده
    public static ServiceResult<bool> ToFailure<T>(this ServiceResult<T> result) => Fail(result.Status, result.Code!, result.Message!);
}
