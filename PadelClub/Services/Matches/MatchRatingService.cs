using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// امتیازدهی بازیکنان به هم‌بازی‌ها. از لحظه‌ی شروع بازی تا ۷ روز بعد از پایان باز است
// فقط برای مچ‌هایی که زمین تأییدشده داشته‌اند، تا با مچ ساختگی نتوان امتیاز ساخت
public class MatchRatingService(AppDbContext db, TimeProvider time)
{
    public const int WindowDaysAfterEnd = 7;

    private static readonly CourtBookingStatus[] LiveBookings =
        { CourtBookingStatus.Confirmed, CourtBookingStatus.CheckedIn, CourtBookingStatus.Completed };

    private sealed record MatchWindow(bool BookingLive, DateTime? Start, DateTime? End, List<int> AcceptedIds);

    public async Task<ServiceResult<MatchRatingStateDto>> GetStateAsync(int matchId, int profileId, CancellationToken ct)
    {
        var window = await LoadWindowAsync(matchId, ct);
        if (window is null) return ServiceResult<MatchRatingStateDto>.Fail(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");

        var (can, reason, opens, closes) = Evaluate(window, profileId, time.GetUtcNow().UtcDateTime);

        var others = window.AcceptedIds.Where(id => id != profileId).ToList();
        var profiles = await db.PlayerProfiles.AsNoTracking().Where(p => others.Contains(p.Id))
            .Select(p => new { p.Id, Name = p.User.Name + " " + p.User.LastName, p.AvatarUrl, p.AvatarUpdatedAt, p.ProfileImage }).ToListAsync(ct);
        var mine = await db.MatchPlayerRatings.AsNoTracking()
            .Where(r => r.MatchId == matchId && r.RaterPlayerProfileId == profileId).ToListAsync(ct);

        var players = profiles.Select(p =>
        {
            var r = mine.FirstOrDefault(x => x.RatedPlayerProfileId == p.Id);
            return new RatablePlayerDto(p.Id, p.Name, CardQueryService.Avatar(p.AvatarUrl, p.AvatarUpdatedAt, p.ProfileImage), r?.Score, r?.Tags, r?.Comment);
        }).ToList();

        return ServiceResult<MatchRatingStateDto>.Success(new MatchRatingStateDto(can, reason, opens, closes, players));
    }

    public async Task<ServiceResult<bool>> SubmitAsync(int matchId, int profileId, SubmitRatingDto dto, CancellationToken ct)
    {
        if (dto.Score is < 1 or > 5) return ServiceResult.Fail(400, "INVALID_SCORE", "امتیاز باید بین ۱ تا ۵ باشد");
        if (dto.RatedPlayerProfileId == profileId) return ServiceResult.Fail(400, "SELF_RATING", "به خودتان نمی‌توانید امتیاز بدهید");

        var window = await LoadWindowAsync(matchId, ct);
        if (window is null) return ServiceResult.Fail(404, "MATCH_NOT_FOUND", "مچ پیدا نشد");

        var (can, reason, _, _) = Evaluate(window, profileId, time.GetUtcNow().UtcDateTime);
        if (!can) return ServiceResult.Fail(409, "RATING_CLOSED", reason ?? "امتیازدهی ممکن نیست");
        if (!window.AcceptedIds.Contains(dto.RatedPlayerProfileId))
            return ServiceResult.Fail(400, "NOT_A_PARTICIPANT", "این بازیکن در این بازی نبوده است");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // یک امتیاز برای هر جفت؛ تا پایان مهلت قابل ویرایش است
        var rating = await db.MatchPlayerRatings.FirstOrDefaultAsync(r => r.MatchId == matchId
            && r.RaterPlayerProfileId == profileId && r.RatedPlayerProfileId == dto.RatedPlayerProfileId, ct);
        if (rating is null)
        {
            rating = new MatchPlayerRating { MatchId = matchId, RaterPlayerProfileId = profileId, RatedPlayerProfileId = dto.RatedPlayerProfileId };
            db.MatchPlayerRatings.Add(rating);
        }
        rating.Score = dto.Score;
        rating.Tags = dto.Tags;
        rating.Comment = string.IsNullOrWhiteSpace(dto.Comment) ? null : dto.Comment.Trim();
        await db.SaveChangesAsync(ct);

        await RecomputeAsync(dto.RatedPlayerProfileId, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ServiceResult.Done();
    }

    // میانگین و تعداد امتیازهای بازیکن روی پروفایلش ذخیره می‌شود تا کارت‌ها سریع باشند
    private async Task RecomputeAsync(int ratedProfileId, CancellationToken ct)
    {
        var ratings = db.MatchPlayerRatings.Where(r => r.RatedPlayerProfileId == ratedProfileId);
        var count = await ratings.CountAsync(ct);
        var average = count == 0 ? 0 : await ratings.AverageAsync(r => (double)r.Score, ct);

        var profile = await db.PlayerProfiles.FirstAsync(p => p.Id == ratedProfileId, ct);
        profile.RatingCount = count;
        profile.RatingAverage = Math.Round(average, 2);
    }

    private async Task<MatchWindow?> LoadWindowAsync(int matchId, CancellationToken ct)
    {
        var m = await db.Matches.AsNoTracking().Where(x => x.Id == matchId && x.IsActive)
            .Select(x => new
            {
                Live = x.CourtBooking != null && LiveBookings.Contains(x.CourtBooking.Status),
                Start = x.CourtBooking != null ? (DateTime?)x.CourtBooking.CourtTimeSlot.StartTime : null,
                End = x.CourtBooking != null ? (DateTime?)x.CourtBooking.CourtTimeSlot.EndTime : null,
                Accepted = x.Participants.Where(p => p.Status == MatchParticipantStatus.Accepted).Select(p => p.PlayerProfileId).ToList(),
            }).FirstOrDefaultAsync(ct);
        return m is null ? null : new MatchWindow(m.Live, m.Start, m.End, m.Accepted);
    }

    private static (bool Can, string? Reason, DateTime? Opens, DateTime? Closes) Evaluate(MatchWindow w, int profileId, DateTime now)
    {
        if (!w.AcceptedIds.Contains(profileId)) return (false, "شما در این بازی شرکت نداشته‌اید", null, null);
        if (!w.BookingLive || w.Start is null || w.End is null)
            return (false, "امتیازدهی فقط برای بازی با زمین رزروشده ممکن است", null, null);
        if (w.AcceptedIds.Count < 2) return (false, "بازی هم‌بازی نداشته است", null, null);

        var opens = w.Start.Value;
        var closes = w.End.Value.AddDays(WindowDaysAfterEnd);
        if (now < opens) return (false, "امتیازدهی بعد از شروع بازی باز می‌شود", opens, closes);
        if (now > closes) return (false, "مهلت امتیازدهی تمام شده است", opens, closes);
        return (true, null, opens, closes);
    }
}
