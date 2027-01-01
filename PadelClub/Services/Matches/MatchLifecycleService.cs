using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// چرخه‌ی زندگی مچ بر اساس زمان: شروع شد، تمام شد، یا بدون زمین منقضی شد. توسط Worker صدا زده می‌شود
public class MatchLifecycleService(AppDbContext db, TimeProvider time)
{
    private static readonly CourtBookingStatus[] LiveBookings =
        { CourtBookingStatus.Confirmed, CourtBookingStatus.CheckedIn, CourtBookingStatus.Completed };

    private static readonly MatchStatus[] OpenStatuses =
        { MatchStatus.Draft, MatchStatus.Recruiting, MatchStatus.Full, MatchStatus.AwaitingPayment };

    private static readonly MatchStatus[] FinalStatuses =
        { MatchStatus.Cancelled, MatchStatus.Completed, MatchStatus.Expired };

    public async Task<int> AdvanceAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var changed = 0;

        // مچ‌هایی که زمین تأییدشده دارند و زمانشان رسیده
        var played = await db.Matches
            .Where(m => m.IsActive && !FinalStatuses.Contains(m.Status) && m.CourtBooking != null
                        && LiveBookings.Contains(m.CourtBooking.Status) && m.CourtBooking.CourtTimeSlot.StartTime <= now)
            .Select(m => new { Match = m, End = m.CourtBooking!.CourtTimeSlot.EndTime })
            .Take(500).ToListAsync(ct);

        foreach (var x in played)
        {
            var target = x.End <= now ? MatchStatus.Completed : MatchStatus.InProgress;
            if (x.Match.Status == target) continue;
            x.Match.Status = target;
            changed++;
        }

        // مچ بدون زمین که وقتش گذشته
        var abandoned = await db.Matches
            .Where(m => m.IsActive && m.CourtBooking == null && OpenStatuses.Contains(m.Status)
                        && m.PreferredStartAt != null && m.PreferredStartAt < now)
            .Take(500).ToListAsync(ct);
        foreach (var m in abandoned) m.Status = MatchStatus.Expired;
        changed += abandoned.Count;

        if (changed > 0) await db.SaveChangesAsync(ct);
        return changed;
    }
}
