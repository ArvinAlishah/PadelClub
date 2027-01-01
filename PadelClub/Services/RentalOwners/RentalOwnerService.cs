using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;

namespace PadelClub.Services;

// مالک باشگاه (اجاره‌دهنده): درخواست، پروفایل، داشبورد و تأیید توسط ادمین
public class RentalOwnerService(AppDbContext db, SlotService slots, TimeProvider time, ActiveUserCache activeUsers)
{
    private static readonly CourtBookingStatus[] PaidStatuses =
        { CourtBookingStatus.Confirmed, CourtBookingStatus.CheckedIn, CourtBookingStatus.Completed };

    private static readonly MatchStatus[] ActiveMatchStatuses =
        { MatchStatus.Recruiting, MatchStatus.Full, MatchStatus.AwaitingPayment, MatchStatus.Confirmed, MatchStatus.InProgress };

    // ---------- خود مالک ----------
    public async Task<ServiceResult<RentalOwnerDto>> ApplyAsync(int userId, RentalOwnerApplyDto dto, CancellationToken ct)
    {
        if (await db.RentalOwnerProfiles.AnyAsync(r => r.UserId == userId, ct))
            return ServiceResult<RentalOwnerDto>.Fail(409, "ALREADY_APPLIED", "برای این حساب قبلاً درخواست ثبت شده است");

        var profile = new RentalOwnerProfile
        {
            UserId = userId, BusinessName = dto.BusinessName.Trim(), Description = dto.Description,
            ContactNumber = dto.ContactNumber.Trim(), IsVerified = false
        };
        db.RentalOwnerProfiles.Add(profile);
        await db.SaveChangesAsync(ct);

        return await GetMineAsync(userId, ct);
    }

    public async Task<ServiceResult<RentalOwnerDto>> GetMineAsync(int userId, CancellationToken ct)
    {
        var dto = await db.RentalOwnerProfiles.AsNoTracking().Where(r => r.UserId == userId && r.IsActive)
            .Select(r => new RentalOwnerDto(r.Id, r.UserId, r.BusinessName ?? "", r.Description, r.ContactNumber ?? "",
                r.IsVerified, r.Club != null ? r.Club.Id : (int?)null, r.Club != null ? r.Club.Name : null,
                r.Club != null ? r.Club.Status : (ClubStatus?)null))
            .FirstOrDefaultAsync(ct);
        return dto is null
            ? ServiceResult<RentalOwnerDto>.Fail(404, "NOT_OWNER", "شما هنوز درخواست اجاره‌دهندگی ثبت نکرده‌اید")
            : ServiceResult<RentalOwnerDto>.Success(dto);
    }

    public async Task<ServiceResult<RentalOwnerDto>> UpdateAsync(int userId, RentalOwnerUpdateDto dto, CancellationToken ct)
    {
        var profile = await db.RentalOwnerProfiles.FirstOrDefaultAsync(r => r.UserId == userId && r.IsActive, ct);
        if (profile is null) return ServiceResult<RentalOwnerDto>.Fail(404, "NOT_OWNER", "پروفایل اجاره‌دهنده پیدا نشد");

        profile.BusinessName = dto.BusinessName.Trim();
        profile.Description = dto.Description;
        profile.ContactNumber = dto.ContactNumber.Trim();
        await db.SaveChangesAsync(ct);
        return await GetMineAsync(userId, ct);
    }

    // ---------- داشبورد ----------
    public async Task<ServiceResult<RentalOwnerDashboardDto>> GetDashboardAsync(int userId, CancellationToken ct)
    {
        var club = await db.Clubs.AsNoTracking().Where(c => c.IsActive && c.RentalOwnerProfile.UserId == userId)
            .Select(c => new { c.Id, c.Name, c.Status, c.AverageRating, c.RatingCount }).FirstOrDefaultAsync(ct);
        if (club is null)
            return ServiceResult<RentalOwnerDashboardDto>.Success(new RentalOwnerDashboardDto(null, null, null, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));

        var now = time.GetUtcNow().UtcDateTime;
        var (_, tz) = await slots.GetTimingAsync(club.Id, ct);

        // مرز روز و ماه به وقت باشگاه (ماه میلادی) و تبدیل به UTC
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(now, tz);
        var todayStart = ToUtc(localNow.Date, tz);
        var tomorrowStart = todayStart.AddDays(1);
        var weekEnd = todayStart.AddDays(8);
        var monthStart = ToUtc(new DateTime(localNow.Year, localNow.Month, 1), tz);
        var nextMonthStart = ToUtc(new DateTime(localNow.Year, localNow.Month, 1).AddMonths(1), tz);

        var bookings = db.CourtBookings.AsNoTracking().Where(b => b.CourtTimeSlot.Court.ClubId == club.Id);

        var today = await bookings.CountAsync(b => PaidStatuses.Contains(b.Status)
            && b.CourtTimeSlot.StartTime >= todayStart && b.CourtTimeSlot.StartTime < tomorrowStart, ct);
        var next7 = await bookings.CountAsync(b => PaidStatuses.Contains(b.Status)
            && b.CourtTimeSlot.StartTime >= tomorrowStart && b.CourtTimeSlot.StartTime < weekEnd, ct);
        var pending = await bookings.CountAsync(b => b.Status == CourtBookingStatus.PendingPayment && b.HoldExpiresAt > now, ct);

        var month = bookings.Where(b => PaidStatuses.Contains(b.Status)
            && b.CourtTimeSlot.StartTime >= monthStart && b.CourtTimeSlot.StartTime < nextMonthStart);
        var revenue = await month.SumAsync(b => (decimal?)b.TotalPrice, ct) ?? 0m;
        var commission = await db.BookingPriceSnapshots.AsNoTracking()
            .Where(s => month.Select(b => b.Id).Contains(s.CourtBookingId))
            .SumAsync(s => (decimal?)s.CommissionAmount, ct) ?? 0m;

        var courts = await db.Courts.CountAsync(c => c.ClubId == club.Id && c.IsActive, ct);
        var activeMatches = await db.Matches.CountAsync(m => m.IsActive && m.ClubId == club.Id && ActiveMatchStatuses.Contains(m.Status), ct);
        var tournaments = await db.Tournaments.CountAsync(t => t.IsActive && t.ClubId == club.Id && t.StartDate > now
            && (t.Status == TournamentStatus.RegistrationOpen || t.Status == TournamentStatus.RegistrationClosed), ct);

        return ServiceResult<RentalOwnerDashboardDto>.Success(new RentalOwnerDashboardDto(club.Id, club.Name, club.Status,
            courts, today, next7, pending, revenue, commission, revenue - commission, club.AverageRating, club.RatingCount,
            activeMatches, tournaments));
    }

    // ---------- ادمین ----------
    public async Task<PagedResult<RentalOwnerAdminDto>> ListAsync(bool? verified, int page, int pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = db.RentalOwnerProfiles.AsNoTracking().Where(r => r.IsActive);
        if (verified is bool v) query = query.Where(r => r.IsVerified == v);

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(r => r.IsVerified).ThenByDescending(r => r.Id).Skip((p - 1) * size).Take(size)
            .Select(r => new RentalOwnerAdminDto(r.Id, r.UserId, r.User.Name + " " + r.User.LastName, r.User.Mobile,
                r.BusinessName ?? "", r.ContactNumber ?? "", r.IsVerified))
            .ToListAsync(ct);
        return new PagedResult<RentalOwnerAdminDto>(items, total, p, size);
    }

    // تأیید: نقش ClubOwner داده می‌شود و توکن‌های قبلی کاربر باطل می‌شوند تا نقش جدید را ببیند
    public async Task<ServiceResult<bool>> ApproveAsync(int profileId, CancellationToken ct)
    {
        var profile = await db.RentalOwnerProfiles.Include(r => r.User).FirstOrDefaultAsync(r => r.Id == profileId && r.IsActive, ct);
        if (profile is null) return ServiceResult.Fail(404, "NOT_FOUND", "درخواست پیدا نشد");
        if (profile.IsVerified) return ServiceResult.Done();

        var roleId = await db.Roles.Where(r => r.DisplayName == AppRoles.ClubOwner && r.IsActive).Select(r => (int?)r.Id).FirstOrDefaultAsync(ct);
        if (roleId is null) return ServiceResult.Fail(500, "ROLE_MISSING", "نقش ClubOwner تعریف نشده است");

        var link = await db.UserRoles.FirstOrDefaultAsync(r => r.UserId == profile.UserId && r.RoleId == roleId, ct);
        if (link is null) db.UserRoles.Add(new UserRoleEntity { UserId = profile.UserId, RoleId = roleId.Value });
        else link.IsActive = true;

        profile.IsVerified = true;
        profile.User.TokenVersion++;
        Notifier.Add(db, profile.UserId, NotificationType.System, "تأیید اجاره‌دهنده",
            "درخواست شما تأیید شد. با نقش مالک باشگاه دوباره وارد شوید و باشگاه خود را بسازید");
        await db.SaveChangesAsync(ct);
        activeUsers.Invalidate(profile.UserId);
        return ServiceResult.Done();
    }

    public async Task<ServiceResult<bool>> RevokeAsync(int profileId, CancellationToken ct)
    {
        var profile = await db.RentalOwnerProfiles.Include(r => r.User).FirstOrDefaultAsync(r => r.Id == profileId && r.IsActive, ct);
        if (profile is null) return ServiceResult.Fail(404, "NOT_FOUND", "درخواست پیدا نشد");

        var link = await db.UserRoles.Include(r => r.Role)
            .FirstOrDefaultAsync(r => r.UserId == profile.UserId && r.Role.DisplayName == AppRoles.ClubOwner, ct);
        if (link is not null) link.IsActive = false;

        profile.IsVerified = false;
        profile.User.TokenVersion++;
        await db.SaveChangesAsync(ct);
        activeUsers.Invalidate(profile.UserId);
        return ServiceResult.Done();
    }

    private static DateTime ToUtc(DateTime local, TimeZoneInfo tz)
        => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), tz);
}
