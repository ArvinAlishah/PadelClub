using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Enums;

namespace PadelClub.Services;

public sealed class AdminDashboardService(AppDbContext db, TimeProvider time)
{
    private static readonly TimeSpan IranOffset = TimeSpan.FromMinutes(210);
    private static readonly int[] AllowedPeriods = [7, 30, 90];

    public async Task<AdminDashboardOverviewDto> GetOverviewAsync(int days, CancellationToken ct)
    {
        if (!AllowedPeriods.Contains(days)) days = 30;

        var now = time.GetUtcNow().UtcDateTime;
        var localToday = DateOnly.FromDateTime(now + IranOffset);
        var localTomorrow = localToday.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var tomorrowStartUtc = DateTime.SpecifyKind(localTomorrow - IranOffset, DateTimeKind.Utc);
        var todayStartUtc = tomorrowStartUtc.AddDays(-1);
        var firstTrendDate = localToday.AddDays(-(days - 1));
        var periodStartUtc = DateTime.SpecifyKind(
            firstTrendDate.ToDateTime(TimeOnly.MinValue) - IranOffset, DateTimeKind.Utc);

        var users = await GetUserKpisAsync(periodStartUtc, tomorrowStartUtc, ct);
        var clubs = await GetClubKpisAsync(ct);
        var bookings = await GetBookingKpisAsync(todayStartUtc, tomorrowStartUtc, periodStartUtc, ct);
        var finance = await GetFinanceKpisAsync(periodStartUtc, tomorrowStartUtc, ct);
        var matches = await GetMatchKpisAsync(ct);
        var tournaments = await GetTournamentKpisAsync(ct);
        var pendingActions = await GetPendingActionsAsync(ct);
        var trends = await GetTrendsAsync(firstTrendDate, days, days, periodStartUtc, tomorrowStartUtc, ct);
        var recentActivities = await GetRecentActivitiesAsync(ct);

        return new AdminDashboardOverviewDto(
            now,
            days,
            pendingActions,
            users,
            clubs,
            bookings,
            finance,
            matches,
            tournaments,
            trends,
            recentActivities);
    }

    private async Task<AdminUserKpisDto> GetUserKpisAsync(DateTime from, DateTime to, CancellationToken ct)
    {
        var total = await db.Users.CountAsync(ct);
        var active = await db.Users.CountAsync(u => u.IsActive, ct);
        var newInPeriod = await db.Users.CountAsync(
            u => u.CreatedAt != null && u.CreatedAt >= from && u.CreatedAt < to, ct);
        return new AdminUserKpisDto(total, active, newInPeriod);
    }

    private async Task<AdminClubKpisDto> GetClubKpisAsync(CancellationToken ct)
    {
        var total = await db.Clubs.CountAsync(ct);
        var approved = await db.Clubs.CountAsync(c => c.IsActive && c.Status == ClubStatus.Approved, ct);
        var pending = await db.Clubs.CountAsync(c => c.IsActive && c.Status == ClubStatus.PendingReview, ct);
        var suspended = await db.Clubs.CountAsync(c => c.IsActive && c.Status == ClubStatus.Suspended, ct);
        return new AdminClubKpisDto(total, approved, pending, suspended);
    }

    private async Task<AdminBookingKpisDto> GetBookingKpisAsync(
        DateTime todayStartUtc, DateTime tomorrowStartUtc, DateTime periodStartUtc, CancellationToken ct)
    {
        var today = await db.CourtBookings.CountAsync(
            b => b.CourtTimeSlot.StartTime >= todayStartUtc
                 && b.CourtTimeSlot.StartTime < tomorrowStartUtc
                 && b.Status != CourtBookingStatus.CancelledByUser
                 && b.Status != CourtBookingStatus.CancelledByClub
                 && b.Status != CourtBookingStatus.CancelledByAdmin
                 && b.Status != CourtBookingStatus.Expired,
            ct);

        var inPeriod = await db.CourtBookings.CountAsync(
            b => b.CreatedAt >= periodStartUtc, ct);

        var cancelled = await db.CourtBookings.CountAsync(
            b => b.CreatedAt >= periodStartUtc
                 && (b.Status == CourtBookingStatus.CancelledByUser
                     || b.Status == CourtBookingStatus.CancelledByClub
                     || b.Status == CourtBookingStatus.CancelledByAdmin),
            ct);

        return new AdminBookingKpisDto(today, inPeriod, cancelled);
    }

    private async Task<AdminFinanceKpisDto> GetFinanceKpisAsync(
        DateTime from, DateTime to, CancellationToken ct)
    {
        var bookingRevenueQuery = db.CourtBookings
            .Where(b => b.CreatedAt >= from && b.CreatedAt < to
                        && (b.Status == CourtBookingStatus.Confirmed
                            || b.Status == CourtBookingStatus.CheckedIn
                            || b.Status == CourtBookingStatus.Completed))
            .Select(b => b.TotalPrice);
        var bookingRevenue = await SumDecimalAsync(bookingRevenueQuery, ct);

        var ordersCount = await db.Orders.CountAsync(o => o.CreatedAt >= from && o.CreatedAt < to, ct);
        var ordersRevenueQuery = db.Orders
            .Where(o => o.CreatedAt >= from && o.CreatedAt < to
                        && (o.Status == OrderStatus.Paid || o.Status == OrderStatus.Delivered))
            .Select(o => o.TotalAmount);
        var ordersRevenue = await SumDecimalAsync(ordersRevenueQuery, ct);

        var withdrawalsInPeriod = await db.WithdrawalRequests.CountAsync(
            w => w.CreatedAt >= from && w.CreatedAt < to, ct);

        var pendingRows = await db.WithdrawalRequests
            .AsNoTracking()
            .Where(w => w.Status == WithdrawalStatus.Pending)
            .Select(w => w.Amount)
            .ToListAsync(ct);
        var failedWithdrawals = await db.WithdrawalRequests.CountAsync(
            w => w.Status == WithdrawalStatus.Failed, ct);

        return new AdminFinanceKpisDto(
            bookingRevenue,
            ordersCount,
            ordersRevenue,
            withdrawalsInPeriod,
            pendingRows.Count,
            pendingRows.Sum(),
            failedWithdrawals);
    }

    private async Task<AdminMatchKpisDto> GetMatchKpisAsync(CancellationToken ct)
    {
        var active = await db.Matches.CountAsync(
            m => m.IsActive && m.Status != MatchStatus.Cancelled && m.Status != MatchStatus.Expired
                 && m.Status != MatchStatus.Completed && m.Status != MatchStatus.Draft, ct);
        var completed = await db.Matches.CountAsync(
            m => m.IsActive && m.Status == MatchStatus.Completed, ct);
        return new AdminMatchKpisDto(active, completed);
    }

    private async Task<AdminTournamentKpisDto> GetTournamentKpisAsync(CancellationToken ct)
    {
        var active = await db.Tournaments.CountAsync(
            t => t.IsActive
                 && (t.Status == TournamentStatus.RegistrationOpen
                     || t.Status == TournamentStatus.RegistrationClosed
                     || t.Status == TournamentStatus.InProgress), ct);
        var completed = await db.Tournaments.CountAsync(
            t => t.IsActive && t.Status == TournamentStatus.Completed, ct);
        return new AdminTournamentKpisDto(active, completed);
    }

    private async Task<IReadOnlyList<AdminPendingActionDto>> GetPendingActionsAsync(CancellationToken ct)
    {
        var actions = new List<AdminPendingActionDto>();

        var pendingClubs = await db.Clubs.CountAsync(
            c => c.IsActive && c.Status == ClubStatus.PendingReview, ct);
        if (pendingClubs > 0)
            actions.Add(new("clubs.pending", "باشگاه‌های در انتظار تأیید", "درخواست‌های ثبت باشگاه",
                pendingClubs, "high", "/admin/clubs", null));

        var pendingWithdrawalsRows = await db.WithdrawalRequests
            .AsNoTracking()
            .Where(w => w.Status == WithdrawalStatus.Pending)
            .Select(w => new { w.Amount, w.CreatedAt })
            .ToListAsync(ct);
        if (pendingWithdrawalsRows.Count > 0)
            actions.Add(new("withdrawals.pending", "درخواست‌های برداشت در انتظار", "نیازمند بررسی مالی",
                pendingWithdrawalsRows.Count, "high", "/admin/withdrawals",
                pendingWithdrawalsRows.Min(w => w.CreatedAt)));

        var failedWithdrawals = await db.WithdrawalRequests
            .AsNoTracking()
            .Where(w => w.Status == WithdrawalStatus.Failed)
            .OrderBy(w => w.CreatedAt)
            .Select(w => (DateTime?)w.CreatedAt)
            .FirstOrDefaultAsync(ct);
        var failedWithdrawalsCount = await db.WithdrawalRequests.CountAsync(
            w => w.Status == WithdrawalStatus.Failed, ct);
        if (failedWithdrawalsCount > 0)
            actions.Add(new("withdrawals.failed", "برداشت‌های ناموفق", "موارد دارای خطا و نیازمند رسیدگی",
                failedWithdrawalsCount, "high", "/admin/withdrawals", failedWithdrawals));

        var pendingListings = await db.Listings
            .AsNoTracking()
            .Where(l => l.IsActive && l.Status == ListingStatus.PendingReview)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Oldest = g.Min(x => x.CreatedAt) })
            .FirstOrDefaultAsync(ct);
        if (pendingListings is { Count: > 0 })
            actions.Add(new("listings.pending", "آگهی‌های در انتظار بررسی", "صف بازبینی آگهی‌ها",
                pendingListings.Count, "normal", "/admin/requests", pendingListings.Oldest));

        var pendingRevisions = await db.ListingRevisions
            .AsNoTracking()
            .Where(r => r.IsActive && r.Status == ListingRevisionStatus.Pending)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Oldest = g.Min(x => x.CreatedAt) })
            .FirstOrDefaultAsync(ct);
        if (pendingRevisions is { Count: > 0 })
            actions.Add(new("revisions.pending", "ویرایش آگهی‌های در انتظار", "نسخه‌های اصلاحی آگهی‌ها",
                pendingRevisions.Count, "normal", "/admin/revisions", pendingRevisions.Oldest));

        var pendingCoaches = await db.Coaches.CountAsync(c => c.IsActive && !c.IsVerified, ct);
        if (pendingCoaches > 0)
            actions.Add(new("coaches.pending", "مربیان در انتظار تأیید", "پروفایل‌های تأییدنشده",
                pendingCoaches, "normal", "/admin/coaches", null));

        var openFeedback = await db.Feedbacks
            .AsNoTracking()
            .Where(f => f.IsActive && (f.Status == FeedbackStatus.Pending || f.Status == FeedbackStatus.InReview))
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Oldest = g.Min(x => x.CreatedAt) })
            .FirstOrDefaultAsync(ct);
        if (openFeedback is { Count: > 0 })
            actions.Add(new("feedback.open", "بازخوردهای در انتظار بررسی", "پیام‌های باز کاربران",
                openFeedback.Count, "normal", "/admin/feedback", openFeedback.Oldest));

        return actions
            .OrderByDescending(a => a.Priority == "high")
            .ThenByDescending(a => a.Count)
            .ToList();
    }

    private async Task<IReadOnlyList<AdminTrendPointDto>> GetTrendsAsync(
        DateOnly firstDate, int days, int _,
        DateTime from, DateTime to, CancellationToken ct)
    {
        var buckets = Enumerable.Range(0, days)
            .Select(offset => firstDate.AddDays(offset))
            .ToDictionary(date => date, _ => new TrendBucket());

        var createdAtValues = await db.Users
            .AsNoTracking()
            .Where(u => u.CreatedAt != null && u.CreatedAt >= from && u.CreatedAt < to)
            .Select(u => u.CreatedAt!.Value)
            .ToListAsync(ct);
        foreach (var createdAt in createdAtValues)
        {
            var day = DateOnly.FromDateTime(createdAt + IranOffset);
            if (buckets.TryGetValue(day, out var bucket)) bucket.NewUsers++;
        }

        var bookingRows = await db.CourtBookings
            .AsNoTracking()
            .Where(b => b.CreatedAt >= from && b.CreatedAt < to)
            .Select(b => new { b.CreatedAt, b.Status, b.TotalPrice })
            .ToListAsync(ct);
        foreach (var row in bookingRows)
        {
            var day = DateOnly.FromDateTime(row.CreatedAt + IranOffset);
            if (!buckets.TryGetValue(day, out var bucket)) continue;
            bucket.Bookings++;
            if (row.Status is CourtBookingStatus.Confirmed
                or CourtBookingStatus.CheckedIn or CourtBookingStatus.Completed)
                bucket.Revenue += row.TotalPrice;
        }

        return buckets
            .OrderBy(pair => pair.Key)
            .Select(pair => new AdminTrendPointDto(
                pair.Key, pair.Value.NewUsers, pair.Value.Bookings, pair.Value.Revenue))
            .ToList();
    }

    private async Task<IReadOnlyList<AdminRecentActivityDto>> GetRecentActivitiesAsync(CancellationToken ct)
    {
        var activities = new List<AdminRecentActivityDto>();

        var newUsers = await db.Users
            .AsNoTracking()
            .Where(u => u.CreatedAt != null)
            .OrderByDescending(u => u.CreatedAt)
            .Take(5)
            .Select(u => new { u.Id, Name = u.Name + " " + u.LastName, CreatedAt = u.CreatedAt!.Value })
            .ToListAsync(ct);
        activities.AddRange(newUsers.Select(u => new AdminRecentActivityDto(
            $"user-{u.Id}", "user", "ثبت‌نام کاربر جدید", string.IsNullOrWhiteSpace(u.Name) ? "کاربر جدید" : u.Name,
            "success", "عضو جدید", u.CreatedAt, "/admin/users")));

        var bookings = await db.CourtBookings
            .AsNoTracking()
            .OrderByDescending(b => b.CreatedAt)
            .Take(5)
            .Select(b => new { b.Id, b.TotalPrice, b.Status, b.CreatedAt })
            .ToListAsync(ct);
        activities.AddRange(bookings.Select(b => new AdminRecentActivityDto(
            $"booking-{b.Id}", "booking", "رزرو جدید", $"رزرو #{b.Id}",
            BookingTone(b.Status), BookingLabel(b.Status), b.CreatedAt, "/admin/bookings")));

        var approvals = await db.ClubStatusHistories
            .AsNoTracking()
            .Where(h => h.ToStatus == ClubStatus.Approved)
            .OrderByDescending(h => h.CreatedAt)
            .Take(5)
            .Select(h => new { h.Id, ClubName = h.Club.Name, h.CreatedAt })
            .ToListAsync(ct);
        activities.AddRange(approvals.Select(h => new AdminRecentActivityDto(
            $"club-{h.Id}", "club", "تأیید باشگاه", h.ClubName,
            "success", "تأییدشده", h.CreatedAt, "/admin/clubs")));

        var withdrawals = await db.WithdrawalRequests
            .AsNoTracking()
            .OrderByDescending(w => w.CreatedAt)
            .Take(5)
            .Select(w => new { w.Id, w.Amount, w.Status, w.CreatedAt })
            .ToListAsync(ct);
        activities.AddRange(withdrawals.Select(w => new AdminRecentActivityDto(
            $"withdrawal-{w.Id}", "withdrawal", "درخواست برداشت", $"مبلغ {w.Amount:N0} تومان",
            WithdrawalTone(w.Status), WithdrawalLabel(w.Status), w.CreatedAt, "/admin/withdrawals")));

        var audits = await db.AuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .Take(5)
            .Select(a => new { a.Id, a.Action, a.EntityType, a.CreatedAt })
            .ToListAsync(ct);
        activities.AddRange(audits.Select(a => new AdminRecentActivityDto(
            $"audit-{a.Id}", "admin", "اقدام مدیریتی", $"{a.EntityType} · {a.Action}",
            "info", "ثبت‌شده", a.CreatedAt, "/admin/audit")));

        return activities
            .OrderByDescending(a => a.OccurredAt)
            .Take(10)
            .ToList();
    }

    private async Task<decimal> SumDecimalAsync(IQueryable<decimal> query, CancellationToken ct)
    {
        // SQLite در تست‌ها و میزبان محلی جمع decimal را در SQL پشتیبانی نمی‌کند.
        if (db.Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true)
            return (await query.ToListAsync(ct)).Sum();
        return await query.SumAsync(ct);
    }

    private static string BookingTone(CourtBookingStatus status) => status switch
    {
        CourtBookingStatus.Confirmed or CourtBookingStatus.CheckedIn or CourtBookingStatus.Completed => "success",
        CourtBookingStatus.CancelledByUser or CourtBookingStatus.CancelledByClub
            or CourtBookingStatus.CancelledByAdmin => "danger",
        CourtBookingStatus.Expired or CourtBookingStatus.NoShow => "warning",
        _ => "info"
    };

    private static string BookingLabel(CourtBookingStatus status) => status switch
    {
        CourtBookingStatus.PendingPayment => "در انتظار پرداخت",
        CourtBookingStatus.Confirmed => "تأییدشده",
        CourtBookingStatus.CheckedIn => "حاضر شده",
        CourtBookingStatus.Completed => "تکمیل‌شده",
        CourtBookingStatus.CancelledByUser => "لغو توسط کاربر",
        CourtBookingStatus.CancelledByClub => "لغو توسط باشگاه",
        CourtBookingStatus.CancelledByAdmin => "لغو توسط مدیر",
        CourtBookingStatus.Expired => "منقضی‌شده",
        CourtBookingStatus.NoShow => "عدم حضور",
        _ => "نامشخص"
    };

    private static string WithdrawalTone(WithdrawalStatus status) => status switch
    {
        WithdrawalStatus.Paid or WithdrawalStatus.Approved => "success",
        WithdrawalStatus.Rejected or WithdrawalStatus.Failed => "danger",
        _ => "warning"
    };

    private static string WithdrawalLabel(WithdrawalStatus status) => status switch
    {
        WithdrawalStatus.Pending => "در انتظار بررسی",
        WithdrawalStatus.Approved => "تأییدشده",
        WithdrawalStatus.Rejected => "ردشده",
        WithdrawalStatus.Paid => "پرداخت‌شده",
        WithdrawalStatus.Failed => "ناموفق",
        _ => "نامشخص"
    };

    private sealed class TrendBucket
    {
        public int NewUsers { get; set; }
        public int Bookings { get; set; }
        public decimal Revenue { get; set; }
    }
}
