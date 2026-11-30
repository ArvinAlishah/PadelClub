using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// چه کسی می‌تواند یک باشگاه را مدیریت کند؛ همه‌ی ماژول‌ها از همین یک کلاس استفاده می‌کنند
public class ClubAccessService(AppDbContext db)
{
    public async Task<bool> IsOwnerAsync(int clubId, int userId, CancellationToken ct)
        => await db.Clubs.AnyAsync(c => c.Id == clubId && c.RentalOwnerProfile.UserId == userId, ct);

    // مالک، مدیر باشگاه یا ادمین
    public async Task<bool> CanManageAsync(int clubId, int userId, bool isAdmin, CancellationToken ct)
        => isAdmin
           || await IsOwnerAsync(clubId, userId, ct)
           || await db.ClubStaffs.AnyAsync(s => s.ClubId == clubId && s.UserId == userId && s.IsActive
                                                && s.Position == ClubStaffPosition.Manager, ct);

    // علاوه بر مدیریت، کارمندان عادی هم (مثل چک‌این)
    public async Task<bool> CanOperateAsync(int clubId, int userId, bool isAdmin, CancellationToken ct)
        => isAdmin
           || await IsOwnerAsync(clubId, userId, ct)
           || await db.ClubStaffs.AnyAsync(s => s.ClubId == clubId && s.UserId == userId && s.IsActive, ct);
}
