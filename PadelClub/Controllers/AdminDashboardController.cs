using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Enums;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/admin/dashboard")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminDashboardController : ApiControllerBase
{
    // ایران از ۱۴۰۱ ساعت تابستانی ندارد و همیشه +۰۳:۳۰ است
    private static readonly TimeSpan IranOffset = TimeSpan.FromMinutes(210);

    private readonly TimeProvider _time;
    private readonly AdminDashboardService _overview;

    public AdminDashboardController(AppDbContext db, TimeProvider time) : base(db)
    {
        _time = time;
        _overview = new AdminDashboardService(db, time);
    }

    [HttpGet("overview")]
    public async Task<ActionResult<AdminDashboardOverviewDto>> Overview(
        [FromQuery] int days = 30, CancellationToken ct = default)
        => Ok(await _overview.GetOverviewAsync(days, ct));

    [HttpGet]
    public async Task<ActionResult<AdminDashboardDto>> Get(CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var cutoff30d = now.AddDays(-30);
        var todayStartLocal = (now + IranOffset).Date;
        var todayStartUtc = todayStartLocal - IranOffset;

        var usersTotal = await Db.Users.CountAsync(ct);
        var usersActive = await Db.Users.CountAsync(u => u.IsActive, ct);
        var usersActive30d = await Db.Users.CountAsync(
            u => u.IsActive && u.LastLoginAt != null && u.LastLoginAt >= cutoff30d, ct);

        var clubsApproved = await Db.Clubs.CountAsync(c => c.IsActive && c.Status == ClubStatus.Approved, ct);
        var clubsPending = await Db.Clubs.CountAsync(c => c.IsActive && c.Status == ClubStatus.PendingReview, ct);
        var clubsSuspended = await Db.Clubs.CountAsync(c => c.IsActive && c.Status == ClubStatus.Suspended, ct);

        var bookingsToday = await Db.CourtBookings.CountAsync(b => b.CreatedAt >= todayStartUtc, ct);
        var bookings30d = await Db.CourtBookings.CountAsync(b => b.CreatedAt >= cutoff30d, ct);
        var revenue30d = await Db.CourtBookings
            .Where(b => b.CreatedAt >= cutoff30d
                && (b.Status == CourtBookingStatus.Confirmed
                    || b.Status == CourtBookingStatus.CheckedIn
                    || b.Status == CourtBookingStatus.Completed))
            .SumAsync(b => (decimal?)b.TotalPrice, ct) ?? 0m;

        var matchesOpen = await Db.Matches.CountAsync(m => m.IsActive
            && (m.Status == MatchStatus.Recruiting
                || m.Status == MatchStatus.Full
                || m.Status == MatchStatus.AwaitingPayment
                || m.Status == MatchStatus.Confirmed
                || m.Status == MatchStatus.InProgress), ct);
        var matchesCompleted30d = await Db.Matches.CountAsync(m => m.IsActive
            && m.Status == MatchStatus.Completed
            && m.CourtBooking != null
            && m.CourtBooking.CourtTimeSlot.StartTime >= cutoff30d, ct);

        var coachesPending = await Db.Coaches.CountAsync(c => c.IsActive && !c.IsVerified, ct);
        var listingsPending = await Db.Listings.CountAsync(l => l.Status == ListingStatus.PendingReview, ct);
        var withdrawalsPending = await Db.WithdrawalRequests.CountAsync(w => w.Status == WithdrawalStatus.Pending, ct);

        return new AdminDashboardDto(
            usersTotal, usersActive, usersActive30d,
            clubsApproved, clubsPending, clubsSuspended,
            bookingsToday, bookings30d, revenue30d,
            matchesOpen, matchesCompleted30d,
            coachesPending, listingsPending, withdrawalsPending);
    }
}
