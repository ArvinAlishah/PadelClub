using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// تبدیل شناسه کاربر به شناسه پروفایل بازیکن
public class PlayerProfileService(AppDbContext db)
{
    public async Task<int?> FindProfileIdAsync(int userId, CancellationToken ct)
        => await db.PlayerProfiles.AsNoTracking().Where(p => p.UserId == userId)
            .Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);

    // پروفایل هنگام اولین استفاده ساخته می‌شود
    public async Task<int> GetOrCreateProfileIdAsync(int userId, CancellationToken ct)
    {
        var id = await FindProfileIdAsync(userId, ct);
        if (id is not null) return id.Value;

        var profile = new PlayerProfile { UserId = userId, Status = PlayerStatusEnum.Online };
        db.PlayerProfiles.Add(profile);
        await db.SaveChangesAsync(ct);
        return profile.Id;
    }
}
