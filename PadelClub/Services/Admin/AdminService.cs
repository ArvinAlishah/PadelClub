using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// پنل تخصصی ادمین: دیدن همه‌چیز و فعال/غیرفعال‌کردن. هر تغییر دلیل می‌خواهد و در AuditLog ثبت می‌شود
public class AdminService(AppDbContext db, AuditService audit, BookingService bookings, MatchResultService results, TimeProvider time)
{
    private static readonly CourtBookingStatus[] PaidStatuses =
        { CourtBookingStatus.Confirmed, CourtBookingStatus.CheckedIn, CourtBookingStatus.Completed };

    private static readonly MatchStatus[] OpenMatchStatuses =
        { MatchStatus.Recruiting, MatchStatus.Full, MatchStatus.AwaitingPayment, MatchStatus.Confirmed, MatchStatus.InProgress };

    // ---------- داشبورد ----------

    public async Task<AdminDashboardDto> DashboardAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var since = now.AddDays(-30);
        var today = now.Date;

        var revenue = await db.CourtBookings.AsNoTracking()
            .Where(b => PaidStatuses.Contains(b.Status) && b.CreatedAt >= since)
            .SumAsync(b => (decimal?)b.TotalPrice, ct) ?? 0;

        // کوئری‌ها پشت‌سرهم اجرا می‌شوند (DbContext همزمانی ندارد)
        return new AdminDashboardDto(
            await db.Users.CountAsync(ct),
            await db.Users.CountAsync(u => u.IsActive, ct),
            await db.Users.CountAsync(u => u.LastLoginAt != null && u.LastLoginAt >= since, ct),
            await db.Clubs.CountAsync(c => c.IsActive && c.Status == ClubStatus.Approved, ct),
            await db.Clubs.CountAsync(c => c.IsActive && c.Status == ClubStatus.PendingReview, ct),
            await db.Clubs.CountAsync(c => c.IsActive && c.Status == ClubStatus.Suspended, ct),
            await db.CourtBookings.CountAsync(b => b.CreatedAt >= today, ct),
            await db.CourtBookings.CountAsync(b => b.CreatedAt >= since, ct),
            revenue,
            await db.Matches.CountAsync(m => m.IsActive && OpenMatchStatuses.Contains(m.Status), ct),
            await db.Matches.CountAsync(m => m.IsActive && m.Status == MatchStatus.Completed && m.CourtBooking != null && m.CourtBooking.CourtTimeSlot.EndTime >= since, ct),
            await db.Coaches.CountAsync(c => c.IsActive && !c.IsVerified, ct),
            await db.Listings.CountAsync(l => l.IsActive && l.Status == ListingStatus.PendingReview, ct),
            await db.WithdrawalRequests.CountAsync(w => w.Status == WithdrawalStatus.Pending, ct));
    }

    // ---------- رزروها ----------

    public async Task<PagedResult<AdminBookingRowDto>> SearchBookingsAsync(
        CourtBookingStatus? status, int? clubId, DateTime? from, DateTime? to, string? q, int page, int pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = db.CourtBookings.AsNoTracking().AsQueryable();
        if (status is CourtBookingStatus s) query = query.Where(b => b.Status == s);
        if (clubId is int c) query = query.Where(b => b.CourtTimeSlot.Court.ClubId == c);
        if (from is DateTime f) { var fu = SlotService.ToUtc(f); query = query.Where(b => b.CourtTimeSlot.StartTime >= fu); }
        if (to is DateTime t) { var tu = SlotService.ToUtc(t); query = query.Where(b => b.CourtTimeSlot.StartTime < tu); }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(b => b.BookerPlayerProfile.User.Mobile.Contains(term)
                || (b.BookerPlayerProfile.User.Name + " " + b.BookerPlayerProfile.User.LastName).Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(b => b.Id).Skip((p - 1) * size).Take(size).Select(BookingRow).ToListAsync(ct);
        return new PagedResult<AdminBookingRowDto>(items, total, p, size);
    }

    public async Task<ServiceResult<AdminBookingDetailDto>> BookingDetailAsync(int id, CancellationToken ct)
    {
        var b = await db.CourtBookings.AsNoTracking().Where(x => x.Id == id).Select(BookingRow).FirstOrDefaultAsync(ct);
        if (b is null) return ServiceResult<AdminBookingDetailDto>.Fail(404, "BOOKING_NOT_FOUND", "رزرو پیدا نشد");

        var extra = await db.CourtBookings.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.MinimumRequiredPayment, x.HoldExpiresAt, x.ConfirmedAt, x.MatchId }).FirstAsync(ct);
        var payments = await db.Payments.AsNoTracking().Where(x => x.BookingParticipant.CourtBookingId == id)
            .OrderBy(x => x.Id).Select(x => new AdminPaymentDto(x.Id, x.Amount, x.Gateway, x.TrackingCode, x.Status, x.CreatedAt, x.PaidAt))
            .ToListAsync(ct);

        return ServiceResult<AdminBookingDetailDto>.Success(new AdminBookingDetailDto(
            b, extra.MinimumRequiredPayment, extra.HoldExpiresAt, extra.ConfirmedAt, extra.MatchId, payments));
    }

    // لغو توسط ادمین؛ بازپرداخت و پیامدهای مالی همان منطق BookingService است
    public async Task<ServiceResult<decimal>> CancelBookingAsync(int id, int adminId, string reason, CancellationToken ct)
    {
        var before = await db.CourtBookings.AsNoTracking().Where(x => x.Id == id).Select(x => (CourtBookingStatus?)x.Status).FirstOrDefaultAsync(ct);
        if (before is null) return ServiceResult<decimal>.Fail(404, "BOOKING_NOT_FOUND", "رزرو پیدا نشد");

        var result = await bookings.CancelAsync(id, adminId, null, CancelActor.Admin, ct);
        if (!result.Ok) return result;

        audit.Record(adminId, "booking.cancel", "CourtBooking", id, new { Status = before }, new { Status = CourtBookingStatus.CancelledByAdmin, Reason = reason, Refunded = result.Value });
        await db.SaveChangesAsync(ct);
        return result;
    }

    // ---------- مچ‌ها ----------

    public async Task<PagedResult<AdminMatchRowDto>> SearchMatchesAsync(
        MatchStatus? status, bool? active, string? q, int page, int pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = db.Matches.AsNoTracking().AsQueryable();
        if (status is MatchStatus s) query = query.Where(m => m.Status == s);
        if (active is bool a) query = query.Where(m => m.IsActive == a);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(m => m.Title.Contains(term)
                || m.CreatorPlayerProfile.User.Mobile.Contains(term)
                || (m.CreatorPlayerProfile.User.Name + " " + m.CreatorPlayerProfile.User.LastName).Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(m => m.Id).Skip((p - 1) * size).Take(size).Select(MatchRowExpr()).ToListAsync(ct);
        return new PagedResult<AdminMatchRowDto>(items, total, p, size);
    }

    public async Task<ServiceResult<AdminMatchDetailDto>> MatchDetailAsync(int id, CancellationToken ct)
    {
        var row = await db.Matches.AsNoTracking().Where(m => m.Id == id).Select(MatchRowExpr()).FirstOrDefaultAsync(ct);
        if (row is null) return ServiceResult<AdminMatchDetailDto>.Fail(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");

        var participants = await db.MatchParticipants.AsNoTracking().Where(p => p.MatchId == id && p.IsActive)
            .OrderBy(p => p.Id)
            .Select(p => new AdminParticipantDto(p.PlayerProfileId, p.PlayerProfile.User.Name + " " + p.PlayerProfile.User.LastName, p.Status, p.ShareAmount))
            .ToListAsync(ct);

        var result = await db.MatchResults.AsNoTracking().Include(r => r.Sets).Include(r => r.Players)
            .FirstOrDefaultAsync(r => r.MatchId == id, ct);

        PlayedMatchResultDto? dto = null;
        if (result is not null)
        {
            var names = participants.ToDictionary(x => x.PlayerProfileId, x => x.Name);
            dto = new PlayedMatchResultDto(id, result.WinnerTeam,
                result.Players.OrderBy(p => p.Team).Select(p => new ResultPlayerDto(p.PlayerProfileId, names.GetValueOrDefault(p.PlayerProfileId, "بازیکن"), null, p.Team, p.IsWinner)).ToList(),
                result.Sets.OrderBy(s => s.SetNumber).Select(s => new MatchSetScoreDto(s.TeamAGames, s.TeamBGames)).ToList(),
                result.RecordedAt, false, null);
        }

        return ServiceResult<AdminMatchDetailDto>.Success(new AdminMatchDetailDto(row, participants, dto, result is { IsActive: false }));
    }

    // غیرفعال‌سازی فقط مچ را از دید عموم پنهان می‌کند؛ هیچ پولی جابه‌جا نمی‌شود
    public async Task<ServiceResult<bool>> SetMatchActiveAsync(int id, bool active, int adminId, string reason, CancellationToken ct)
    {
        var m = await db.Matches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null) return ServiceResult.Fail(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");
        if (m.IsActive == active) return ServiceResult.Done();

        audit.Record(adminId, active ? "match.activate" : "match.deactivate", "Match", id, new { m.IsActive }, new { IsActive = active, Reason = reason });
        m.IsActive = active;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // باطل‌کردن نتیجه‌ی ثبت‌شده (مثلاً نتیجه‌ی ساختگی)؛ از آمار بازیکن‌ها حذف می‌شود و سازنده دوباره نمی‌تواند ثبت کند
    public async Task<ServiceResult<bool>> SetResultVoidedAsync(int matchId, bool voided, int adminId, string reason, CancellationToken ct)
    {
        var r = await db.MatchResults.FirstOrDefaultAsync(x => x.MatchId == matchId, ct);
        if (r is null) return ServiceResult.Fail(404, "RESULT_NOT_FOUND", "نتیجه‌ای ثبت نشده است");
        if (r.IsActive != voided) return ServiceResult.Done();

        audit.Record(adminId, voided ? "match.result.void" : "match.result.restore", "MatchResult", r.Id, new { r.IsActive }, new { IsActive = !voided, Reason = reason });
        r.IsActive = !voided;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // ---------- مربیان ----------

    public async Task<PagedResult<AdminCoachRowDto>> SearchCoachesAsync(bool? verified, bool? active, string? q, int page, int pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = db.Coaches.AsNoTracking().AsQueryable();
        if (verified is bool v) query = query.Where(c => c.IsVerified == v);
        if (active is bool a) query = query.Where(c => c.IsActive == a);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(c => c.User.Mobile.Contains(term) || (c.User.Name + " " + c.User.LastName).Contains(term) || c.Specialization.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(c => c.IsVerified).ThenByDescending(c => c.Id).Skip((p - 1) * size).Take(size)
            .Select(c => new AdminCoachRowDto(c.Id, c.UserId, c.User.Name + " " + c.User.LastName, c.User.Mobile, c.Specialization,
                c.ExperienceYears, c.HourlyRate, c.IsVerified, c.IsActive, c.TotalStudents, c.AverageRating))
            .ToListAsync(ct);
        return new PagedResult<AdminCoachRowDto>(items, total, p, size);
    }

    public async Task<ServiceResult<bool>> SetCoachVerifiedAsync(int id, bool verified, int adminId, string reason, CancellationToken ct)
    {
        var c = await db.Coaches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return ServiceResult.Fail(404, "COACH_NOT_FOUND", "مربی پیدا نشد");

        audit.Record(adminId, verified ? "coach.verify" : "coach.unverify", "Coach", id, new { c.IsVerified }, new { IsVerified = verified, Reason = reason });
        c.IsVerified = verified;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    public async Task<ServiceResult<bool>> SetCoachActiveAsync(int id, bool active, int adminId, string reason, CancellationToken ct)
    {
        var c = await db.Coaches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return ServiceResult.Fail(404, "COACH_NOT_FOUND", "مربی پیدا نشد");

        audit.Record(adminId, active ? "coach.activate" : "coach.deactivate", "Coach", id, new { c.IsActive }, new { IsActive = active, Reason = reason });
        c.IsActive = active;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // ---------- باشگاه‌ها و زمین‌ها ----------

    public async Task<PagedResult<AdminClubRowDto>> SearchClubsAsync(ClubStatus? status, string? q, int page, int pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = db.Clubs.AsNoTracking().AsQueryable();
        if (status is ClubStatus s) query = query.Where(c => c.Status == s);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(c => c.Name.Contains(term) || c.City.Name.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(c => c.Status == ClubStatus.PendingReview).ThenByDescending(c => c.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(c => new AdminClubRowDto(c.Id, c.Name, c.City.Name, c.Status, c.IsActive, c.Courts.Count(x => x.IsActive),
                c.RentalOwnerProfile.User.Name + " " + c.RentalOwnerProfile.User.LastName))
            .ToListAsync(ct);
        return new PagedResult<AdminClubRowDto>(items, total, p, size);
    }

    public async Task<List<AdminCourtRowDto>> CourtsOfClubAsync(int clubId, CancellationToken ct)
        => await db.Courts.AsNoTracking().Where(c => c.ClubId == clubId).OrderBy(c => c.Id)
            .Select(c => new AdminCourtRowDto(c.Id, c.ClubId, c.Club.Name, c.Name, c.HourlyRate, c.IsActive)).ToListAsync(ct);

    // غیرفعال‌کردن زمین: رزروهای آینده‌ی فعال مانع می‌شوند تا کسی بی‌خبر بی‌زمین نماند
    public async Task<ServiceResult<bool>> SetCourtActiveAsync(int id, bool active, int adminId, string reason, CancellationToken ct)
    {
        var court = await db.Courts.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (court is null) return ServiceResult.Fail(404, "COURT_NOT_FOUND", "زمین پیدا نشد");
        if (court.IsActive == active) return ServiceResult.Done();

        if (!active)
        {
            var now = time.GetUtcNow().UtcDateTime;
            var live = new[] { CourtBookingStatus.PendingPayment, CourtBookingStatus.Confirmed };
            var hasFuture = await db.CourtBookings.AnyAsync(b => b.CourtTimeSlot.CourtId == id
                && live.Contains(b.Status) && b.CourtTimeSlot.StartTime > now, ct);
            if (hasFuture)
                return ServiceResult.Fail(409, "HAS_FUTURE_BOOKINGS", "این زمین رزرو آینده‌ی فعال دارد؛ ابتدا رزروها را لغو کنید");
        }

        audit.Record(adminId, active ? "court.activate" : "court.deactivate", "Court", id, new { court.IsActive }, new { IsActive = active, Reason = reason });
        court.IsActive = active;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // ---------- کاربران ----------

    public async Task<ServiceResult<AdminUserOverviewDto>> UserOverviewAsync(int id, CancellationToken ct)
    {
        var u = await db.Users.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.Mobile, x.Name, x.LastName, x.Email, x.IsActive, x.LastLoginAt,
                Roles = x.UserRoles.Where(r => r.IsActive).Select(r => r.Role.DisplayName).ToList()
            }).FirstOrDefaultAsync(ct);
        if (u is null) return ServiceResult<AdminUserOverviewDto>.Fail(404, "USER_NOT_FOUND", "کاربر پیدا نشد");

        var profileId = await db.PlayerProfiles.AsNoTracking().Where(p => p.UserId == id).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        var bookingsCount = profileId is int pid ? await db.CourtBookings.CountAsync(b => b.BookerPlayerProfileId == pid, ct) : 0;
        var stats = profileId is int pid2 ? await results.GetStatsAsync(pid2, ct) : null;
        var isCoach = await db.Coaches.AnyAsync(c => c.UserId == id && c.IsActive, ct);

        return ServiceResult<AdminUserOverviewDto>.Success(new AdminUserOverviewDto(
            u.Id, u.Mobile, u.Name, u.LastName, u.Email, u.IsActive, u.LastLoginAt, u.Roles, bookingsCount, stats, isCoach));
    }

    // ---------- لاگ ----------

    public async Task<PagedResult<AuditLogDto>> SearchAuditAsync(
        string? action, string? entityType, int? userId, DateTime? from, DateTime? to, int page, int pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize, 30);
        var query = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(action)) { var a = action.Trim(); query = query.Where(l => l.Action.StartsWith(a)); }
        if (!string.IsNullOrWhiteSpace(entityType)) { var e = entityType.Trim(); query = query.Where(l => l.EntityType == e); }
        if (userId is int uid) query = query.Where(l => l.UserId == uid);
        if (from is DateTime f) query = query.Where(l => l.CreatedAt >= f.ToUniversalTime());
        if (to is DateTime t) query = query.Where(l => l.CreatedAt < t.ToUniversalTime());

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(l => l.Id).Skip((p - 1) * size).Take(size)
            .Select(l => new { l.Id, l.UserId, l.Action, l.EntityType, l.EntityId, l.OldValuesJson, l.NewValuesJson, l.IpAddress, l.CreatedAt }).ToListAsync(ct);

        var ids = rows.Where(r => r.UserId != null).Select(r => r.UserId!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).Select(u => new { u.Id, Name = u.Name + " " + u.LastName }).ToDictionaryAsync(x => x.Id, x => x.Name, ct);

        var items = rows.Select(r => new AuditLogDto(r.Id, r.UserId, r.UserId is int id && names.TryGetValue(id, out var n) ? n : null,
            r.Action, r.EntityType, r.EntityId, r.OldValuesJson, r.NewValuesJson, r.IpAddress, r.CreatedAt)).ToList();
        return new PagedResult<AuditLogDto>(items, total, p, size);
    }

    // ---------- نگاشت‌های مشترک ----------

    private static readonly System.Linq.Expressions.Expression<Func<CourtBooking, AdminBookingRowDto>> BookingRow = b => new AdminBookingRowDto(
        b.Id, b.CourtTimeSlot.Court.Club.Name, b.CourtTimeSlot.Court.Name, b.CourtTimeSlot.StartTime,
        b.BookerPlayerProfile.User.Name + " " + b.BookerPlayerProfile.User.LastName, b.BookerPlayerProfile.User.Mobile,
        b.TotalPrice, b.Status, b.PaymentMode, b.CreatedAt);

    private System.Linq.Expressions.Expression<Func<Match, AdminMatchRowDto>> MatchRowExpr() => m => new AdminMatchRowDto(
        m.Id, m.Title, m.CreatorPlayerProfile.User.Name + " " + m.CreatorPlayerProfile.User.LastName, m.Status, m.IsActive,
        m.Participants.Count(p => p.Status == MatchParticipantStatus.Accepted), m.MaxPlayers,
        db.MatchResults.Any(r => r.MatchId == m.Id), m.CourtBooking != null ? (DateTime?)m.CourtBooking.CourtTimeSlot.StartTime : null,
        m.Club != null ? m.Club.Name : null);
}
