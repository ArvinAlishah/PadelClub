using Microsoft.Extensions.Caching.Memory;

namespace PadelClub.Common;

public sealed record ActiveUserState(int TokenVersion, bool IsActive);

// کش کوتاه‌مدت وضعیت فعال بودن و TokenVersion کاربر برای جلوگیری از کوئری در هر درخواست
public sealed class ActiveUserCache(IMemoryCache cache)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    public static string Key(int userId) => $"auth:active-user:{userId}";

    public ActiveUserState? TryGet(int userId)
        => cache.TryGetValue(Key(userId), out ActiveUserState? cached) ? cached : null;

    public void Set(int userId, ActiveUserState state) => cache.Set(Key(userId), state, Ttl);

    public void Invalidate(int userId) => cache.Remove(Key(userId));
}
