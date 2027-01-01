using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Services;

public class ReviewService(AppDbContext db, TimeProvider time)
{
    public const string GuestName = "بازیکن مهمان";
    private static readonly Regex HtmlTag = new("<[^>]*>", RegexOptions.Compiled);
    private static readonly Regex ControlChars = new(@"[\u0000-\u0008\u000B\u000C\u000E-\u001F]", RegexOptions.Compiled);

    public static string AnonymousRequesterHash(string? ip, string? userAgent, string? clientId)
    {
        var raw = $"fixeh-review-v1|{ip ?? "unknown"}|{userAgent ?? string.Empty}|{clientId ?? string.Empty}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    public async Task<ServiceResult<SubmitReviewResponseDto>> SubmitAsync(string? targetTypeValue, int targetId,
        SubmitReviewDto dto, string requesterHash, CancellationToken ct)
    {
        // تله ضدربات: در صورت پر بودن، بی‌صدا موفق برگردانده می‌شود و ذخیره نمی‌شود
        if (!string.IsNullOrWhiteSpace(dto.Honeypot))
            return ServiceResult<SubmitReviewResponseDto>.Success(new SubmitReviewResponseDto(0, "Pending",
                "نظر شما دریافت شد و پس از بررسی نمایش داده می‌شود."));

        var normalizedType = NormalizeTargetType(targetTypeValue);
        if (normalizedType is null)
            return ServiceResult<SubmitReviewResponseDto>.Fail(400, "INVALID_TARGET_TYPE", "نوع مورد نظر باید باشگاه یا زمین باشد");
        if (targetId <= 0)
            return ServiceResult<SubmitReviewResponseDto>.Fail(400, "INVALID_TARGET", "شناسه مورد نظر معتبر نیست");
        if (dto.Rating < 1 || dto.Rating > 5)
            return ServiceResult<SubmitReviewResponseDto>.Fail(400, "INVALID_RATING", "امتیاز باید بین ۱ تا ۵ باشد");

        var comment = CleanText(dto.Comment);
        if (comment.Length > 2000)
            return ServiceResult<SubmitReviewResponseDto>.Fail(400, "COMMENT_TOO_LONG", "متن نظر حداکثر می‌تواند ۲۰۰۰ کاراکتر باشد");
        if (!string.IsNullOrWhiteSpace(dto.Comment) && comment.Length == 0)
            return ServiceResult<SubmitReviewResponseDto>.Fail(400, "INVALID_COMMENT", "متن نظر معتبر نیست");

        var author = CleanText(dto.AuthorName);
        if (author.Length > 60)
            return ServiceResult<SubmitReviewResponseDto>.Fail(400, "AUTHOR_TOO_LONG", "نام نمایشی حداکثر می‌تواند ۶۰ کاراکتر باشد");
        if (author.Length == 0) author = GuestName;

        var exists = normalizedType == "Club"
            ? await db.Clubs.AnyAsync(c => c.Id == targetId && c.IsActive && c.Status == ClubStatus.Approved, ct)
            : await db.Courts.AnyAsync(c => c.Id == targetId && c.IsActive && c.Club.IsActive && c.Club.Status == ClubStatus.Approved, ct);
        if (!exists)
            return ServiceResult<SubmitReviewResponseDto>.Fail(404, "TARGET_NOT_FOUND", "مورد مورد نظر پیدا نشد");

        var now = time.GetUtcNow();
        var dayAgo = now.AddHours(-24);
        var hasDuplicate = normalizedType == "Club"
            ? await db.ClubReviews.AnyAsync(r => r.ClubId == targetId && r.RequesterHash == requesterHash && r.CreatedAt >= dayAgo, ct)
            : await db.CourtReviews.AnyAsync(r => r.CourtId == targetId && r.RequesterHash == requesterHash && r.CreatedAt >= dayAgo, ct);
        if (hasDuplicate)
            return ServiceResult<SubmitReviewResponseDto>.Fail(429, "REVIEW_RATE_LIMITED",
                "شما در ۲۴ ساعت گذشته برای این مورد نظر ثبت کرده‌اید");

        var cooldown = now.AddSeconds(-60);
        var recent = normalizedType == "Club"
            ? await db.ClubReviews.AnyAsync(r => r.RequesterHash == requesterHash && r.CreatedAt >= cooldown, ct)
            : await db.CourtReviews.AnyAsync(r => r.RequesterHash == requesterHash && r.CreatedAt >= cooldown, ct);
        if (recent)
            return ServiceResult<SubmitReviewResponseDto>.Fail(429, "REVIEW_COOLDOWN", "لطفاً کمی صبر کنید و دوباره تلاش کنید");

        if (normalizedType == "Club")
        {
            var review = new ClubReview
            {
                ClubId = targetId, PlayerProfileId = null, AuthorName = author, Rating = dto.Rating,
                Comment = comment.Length == 0 ? null : comment, Status = ReviewStatus.Pending,
                CreatedAt = now, RequesterHash = requesterHash, IsActive = true
            };
            db.ClubReviews.Add(review);
            await db.SaveChangesAsync(ct);
            return ServiceResult<SubmitReviewResponseDto>.Success(new SubmitReviewResponseDto(review.Id, "Pending",
                "نظر شما ثبت شد و پس از تأیید مدیر نمایش داده می‌شود."));
        }
        else
        {
            var review = new CourtReview
            {
                CourtId = targetId, PlayerProfileId = null, AuthorName = author, Rating = dto.Rating,
                Comment = comment.Length == 0 ? null : comment, Status = ReviewStatus.Pending,
                CreatedAt = now, RequesterHash = requesterHash, IsActive = true
            };
            db.CourtReviews.Add(review);
            await db.SaveChangesAsync(ct);
            return ServiceResult<SubmitReviewResponseDto>.Success(new SubmitReviewResponseDto(review.Id, "Pending",
                "نظر شما ثبت شد و پس از تأیید مدیر نمایش داده می‌شود."));
        }
    }

    public async Task<ServiceResult<ReviewListDto>> GetApprovedAsync(string? targetTypeValue, int targetId,
        int page, int pageSize, CancellationToken ct)
    {
        var type = NormalizeTargetType(targetTypeValue);
        if (type is null)
            return ServiceResult<ReviewListDto>.Fail(400, "INVALID_TARGET_TYPE", "نوع مورد نظر باید باشگاه یا زمین باشد");
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 10;
        if (pageSize > 50) pageSize = 50;

        if (type == "Club")
        {
            if (!await db.Clubs.AnyAsync(c => c.Id == targetId && c.IsActive, ct))
                return ServiceResult<ReviewListDto>.Fail(404, "TARGET_NOT_FOUND", "باشگاه پیدا نشد");
            var query = db.ClubReviews.AsNoTracking().Where(r => r.ClubId == targetId && r.IsActive && r.Status == ReviewStatus.Approved);
            var ratings = await query.Select(r => r.Rating).ToListAsync(ct);
            var total = ratings.Count;
            var rows = await query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(r => new
                {
                    r.Id, r.AuthorName, r.Rating, r.Comment, r.CreatedAt,
                    ProfileName = r.PlayerProfile != null ? r.PlayerProfile.User.Name + " " + r.PlayerProfile.User.LastName : null,
                    AvatarUrl = r.PlayerProfile != null ? r.PlayerProfile.AvatarUrl : null,
                    AvatarUpdatedAt = r.PlayerProfile != null ? r.PlayerProfile.AvatarUpdatedAt : null
                }).ToListAsync(ct);
            var items = rows.Select(r => new PublicReviewDto(r.Id,
                string.IsNullOrWhiteSpace(r.ProfileName) ? (string.IsNullOrWhiteSpace(r.AuthorName) ? GuestName : r.AuthorName) : r.ProfileName,
                r.AvatarUrl is null ? null : AvatarUrls.Versioned(r.AvatarUrl, r.AvatarUpdatedAt),
                r.Rating, r.Comment, r.CreatedAt)).ToList();
            return ServiceResult<ReviewListDto>.Success(BuildList(total, page, pageSize, ratings, items));
        }
        else
        {
            if (!await db.Courts.AnyAsync(c => c.Id == targetId && c.IsActive, ct))
                return ServiceResult<ReviewListDto>.Fail(404, "TARGET_NOT_FOUND", "زمین پیدا نشد");
            var query = db.CourtReviews.AsNoTracking().Where(r => r.CourtId == targetId && r.IsActive && r.Status == ReviewStatus.Approved);
            var ratings = await query.Select(r => r.Rating).ToListAsync(ct);
            var total = ratings.Count;
            var rows = await query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(r => new
                {
                    r.Id, r.AuthorName, r.Rating, r.Comment, r.CreatedAt,
                    ProfileName = r.PlayerProfile != null ? r.PlayerProfile.User.Name + " " + r.PlayerProfile.User.LastName : null,
                    AvatarUrl = r.PlayerProfile != null ? r.PlayerProfile.AvatarUrl : null,
                    AvatarUpdatedAt = r.PlayerProfile != null ? r.PlayerProfile.AvatarUpdatedAt : null
                }).ToListAsync(ct);
            var items = rows.Select(r => new PublicReviewDto(r.Id,
                string.IsNullOrWhiteSpace(r.ProfileName) ? (string.IsNullOrWhiteSpace(r.AuthorName) ? GuestName : r.AuthorName) : r.ProfileName,
                r.AvatarUrl is null ? null : AvatarUrls.Versioned(r.AvatarUrl, r.AvatarUpdatedAt),
                r.Rating, r.Comment, r.CreatedAt)).ToList();
            return ServiceResult<ReviewListDto>.Success(BuildList(total, page, pageSize, ratings, items));
        }
    }

    public async Task<ServiceResult<ReviewSummaryDto>> GetSummaryAsync(string? targetTypeValue, int targetId, CancellationToken ct)
    {
        var type = NormalizeTargetType(targetTypeValue);
        if (type is null)
            return ServiceResult<ReviewSummaryDto>.Fail(400, "INVALID_TARGET_TYPE", "نوع مورد نظر باید باشگاه یا زمین باشد");
        List<int> ratings;
        if (type == "Club")
            ratings = await db.ClubReviews.AsNoTracking()
                .Where(r => r.ClubId == targetId && r.IsActive && r.Status == ReviewStatus.Approved)
                .Select(r => r.Rating).ToListAsync(ct);
        else
            ratings = await db.CourtReviews.AsNoTracking()
                .Where(r => r.CourtId == targetId && r.IsActive && r.Status == ReviewStatus.Approved)
                .Select(r => r.Rating).ToListAsync(ct);
        var histogram = Histogram(ratings);
        double? average = ratings.Count == 0 ? null : Math.Round(ratings.Average(), 1, MidpointRounding.AwayFromZero);
        return ServiceResult<ReviewSummaryDto>.Success(new ReviewSummaryDto(average, ratings.Count, histogram));
    }

    public async Task<ServiceResult<AdminReviewDto>> ModerateAsync(string? targetTypeValue, int id, string action, CancellationToken ct)
    {
        var type = NormalizeTargetType(targetTypeValue);
        if (type is null)
            return ServiceResult<AdminReviewDto>.Fail(400, "INVALID_TARGET_TYPE", "نوع مورد نظر باید باشگاه یا زمین باشد");
        if (type == "Club")
        {
            var review = await db.ClubReviews.Include(r => r.Club).FirstOrDefaultAsync(r => r.Id == id, ct);
            if (review is null) return ServiceResult<AdminReviewDto>.Fail(404, "REVIEW_NOT_FOUND", "نظر پیدا نشد");
            if (action == "delete")
            {
                var dto = new AdminReviewDto(review.Id, type, review.ClubId, review.Club.Name, review.PlayerProfileId,
                    review.AuthorName, review.Rating, review.Comment, review.Status.ToString(), review.CreatedAt);
                db.ClubReviews.Remove(review);
                await db.SaveChangesAsync(ct);
                await RecalculateClubAsync(review.ClubId, ct);
                return ServiceResult<AdminReviewDto>.Success(dto);
            }
            var next = action == "approve" ? ReviewStatus.Approved : ReviewStatus.Rejected;
            review.Status = next;
            review.IsActive = true;
            await db.SaveChangesAsync(ct);
            await RecalculateClubAsync(review.ClubId, ct);
            return ServiceResult<AdminReviewDto>.Success(new AdminReviewDto(review.Id, type, review.ClubId, review.Club.Name,
                review.PlayerProfileId, review.AuthorName, review.Rating, review.Comment, review.Status.ToString(), review.CreatedAt));
        }
        else
        {
            var review = await db.CourtReviews.Include(r => r.Court).FirstOrDefaultAsync(r => r.Id == id, ct);
            if (review is null) return ServiceResult<AdminReviewDto>.Fail(404, "REVIEW_NOT_FOUND", "نظر پیدا نشد");
            if (action == "delete")
            {
                var dto = new AdminReviewDto(review.Id, type, review.CourtId, review.Court.Name, review.PlayerProfileId,
                    review.AuthorName, review.Rating, review.Comment, review.Status.ToString(), review.CreatedAt);
                db.CourtReviews.Remove(review);
                await db.SaveChangesAsync(ct);
                await RecalculateCourtAsync(review.CourtId, ct);
                return ServiceResult<AdminReviewDto>.Success(dto);
            }
            var next = action == "approve" ? ReviewStatus.Approved : ReviewStatus.Rejected;
            review.Status = next;
            review.IsActive = true;
            await db.SaveChangesAsync(ct);
            await RecalculateCourtAsync(review.CourtId, ct);
            return ServiceResult<AdminReviewDto>.Success(new AdminReviewDto(review.Id, type, review.CourtId, review.Court.Name,
                review.PlayerProfileId, review.AuthorName, review.Rating, review.Comment, review.Status.ToString(), review.CreatedAt));
        }
    }

    public async Task<ServiceResult<List<AdminReviewDto>>> GetAdminListAsync(string? targetTypeValue, int? targetId,
        string? statusValue, int page, int pageSize, CancellationToken ct)
    {
        string? type = null;
        if (!string.IsNullOrWhiteSpace(targetTypeValue))
        {
            type = NormalizeTargetType(targetTypeValue);
            if (type is null) return ServiceResult<List<AdminReviewDto>>.Fail(400, "INVALID_TARGET_TYPE", "نوع مورد نظر معتبر نیست");
        }
        ReviewStatus? status = null;
        if (!string.IsNullOrWhiteSpace(statusValue))
        {
            if (!Enum.TryParse<ReviewStatus>(statusValue, true, out var parsed))
                return ServiceResult<List<AdminReviewDto>>.Fail(400, "INVALID_STATUS", "وضعیت نظر معتبر نیست");
            status = parsed;
        }
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 20;
        if (pageSize > 100) pageSize = 100;

        var rows = new List<AdminReviewDto>();
        if (type is null or "Club")
        {
            var q = db.ClubReviews.AsNoTracking().Include(r => r.Club).AsQueryable();
            if (targetId is int cid) q = q.Where(r => r.ClubId == cid);
            if (status is ReviewStatus st) q = q.Where(r => r.Status == st);
            var list = await q.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                .Select(r => new AdminReviewDto(r.Id, "Club", r.ClubId, r.Club.Name, r.PlayerProfileId,
                    r.AuthorName, r.Rating, r.Comment, r.Status.ToString(), r.CreatedAt)).ToListAsync(ct);
            rows.AddRange(list);
        }
        if (type is null or "Court")
        {
            var q = db.CourtReviews.AsNoTracking().Include(r => r.Court).AsQueryable();
            if (targetId is int tid) q = q.Where(r => r.CourtId == tid);
            if (status is ReviewStatus st) q = q.Where(r => r.Status == st);
            var list = await q.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                .Select(r => new AdminReviewDto(r.Id, "Court", r.CourtId, r.Court.Name, r.PlayerProfileId,
                    r.AuthorName, r.Rating, r.Comment, r.Status.ToString(), r.CreatedAt)).ToListAsync(ct);
            rows.AddRange(list);
        }
        return ServiceResult<List<AdminReviewDto>>.Success(rows.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToList());
    }

    private async Task RecalculateClubAsync(int clubId, CancellationToken ct)
    {
        var club = await db.Clubs.FirstOrDefaultAsync(c => c.Id == clubId, ct);
        if (club is null) return;
        var ratings = await db.ClubReviews.Where(r => r.ClubId == clubId && r.IsActive && r.Status == ReviewStatus.Approved)
            .Select(r => r.Rating).ToListAsync(ct);
        club.RatingCount = ratings.Count;
        club.AverageRating = ratings.Count == 0 ? 0 : Math.Round(ratings.Average(), 1, MidpointRounding.AwayFromZero);
        await db.SaveChangesAsync(ct);
    }

    private async Task RecalculateCourtAsync(int courtId, CancellationToken ct)
    {
        var court = await db.Courts.FirstOrDefaultAsync(c => c.Id == courtId, ct);
        if (court is null) return;
        var ratings = await db.CourtReviews.Where(r => r.CourtId == courtId && r.IsActive && r.Status == ReviewStatus.Approved)
            .Select(r => r.Rating).ToListAsync(ct);
        court.RatingCount = ratings.Count;
        court.AverageRating = ratings.Count == 0 ? 0 : Math.Round(ratings.Average(), 1, MidpointRounding.AwayFromZero);
        await db.SaveChangesAsync(ct);
    }

    private static ReviewListDto BuildList(int total, int page, int pageSize, List<int> ratings, List<PublicReviewDto> items)
    {
        var histogram = Histogram(ratings);
        double? avg = ratings.Count == 0 ? null : Math.Round(ratings.Average(), 1, MidpointRounding.AwayFromZero);
        return new ReviewListDto(total, page, pageSize, avg, ratings.Count, histogram, items);
    }

    private static Dictionary<string, int> Histogram(IEnumerable<int> ratings)
    {
        var counts = new Dictionary<string, int> { ["5"] = 0, ["4"] = 0, ["3"] = 0, ["2"] = 0, ["1"] = 0 };
        foreach (var rating in ratings)
            if (rating >= 1 && rating <= 5) counts[rating.ToString()]++;
        return counts;
    }

    private static string? NormalizeTargetType(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value.Equals("Club", StringComparison.OrdinalIgnoreCase)) return "Club";
        if (value.Equals("Court", StringComparison.OrdinalIgnoreCase)) return "Court";
        return null;
    }

    private static string CleanText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var stripped = HtmlTag.Replace(value, " ");
        stripped = ControlChars.Replace(stripped, string.Empty);
        return Regex.Replace(stripped, @"\s+", " ").Trim();
    }
}
