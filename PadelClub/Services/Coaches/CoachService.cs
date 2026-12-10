using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// مربی زیرمجموعه‌ی پروفایل بازیکن است: هر کاربر می‌تواند پروفایل مربی بسازد،
// اما تا تأیید ادمین در لیست عمومی نمی‌آید. دانش‌آموز شدن و رزرو ساعت مربی رایگان و هماهنگی‌محور است (پرداخت بعداً)
public class CoachService(AppDbContext db, TimeProvider time)
{
    private const int MaxFutureDays = 90;
    private const int MaxOpenSlots = 100;
    private static readonly TimeSpan MinSlot = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan MaxSlot = TimeSpan.FromHours(4);

    // ---------- عمومی ----------

    public async Task<PagedResult<CoachCardDto>> SearchAsync(CoachSearchQuery q, CancellationToken ct)
    {
        var (page, size) = Paging.Normalize(q.Page, q.PageSize);
        var query = db.Coaches.AsNoTracking().Where(c => c.IsActive && c.IsVerified && c.User.IsActive);
        if (q.CityId is int cityId) query = query.Where(c => c.User.CityId == cityId);
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var term = q.Q.Trim();
            query = query.Where(c => c.Specialization.Contains(term) || (c.User.Name + " " + c.User.LastName).Contains(term));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(c => c.AverageRating).ThenByDescending(c => c.TotalStudents)
            .Skip((page - 1) * size).Take(size).Select(CardExpr()).ToListAsync(ct);
        return new PagedResult<CoachCardDto>(rows.Select(ToCard).ToList(), total, page, size);
    }

    public async Task<ServiceResult<CoachDetailDto>> GetAsync(int id, int? viewerProfileId, CancellationToken ct)
    {
        var visible = db.Coaches.AsNoTracking().Where(c => c.Id == id && c.IsActive && c.IsVerified && c.User.IsActive);
        var card = await visible.Select(CardExpr()).FirstOrDefaultAsync(ct);
        if (card is null) return ServiceResult<CoachDetailDto>.Fail(404, "COACH_NOT_FOUND", "مربی پیدا نشد");
        var biography = await visible.Select(c => c.Biography).FirstOrDefaultAsync(ct);

        var now = time.GetUtcNow().UtcDateTime;
        var slots = await db.CoachAvailabilities.AsNoTracking()
            .Where(s => s.CoachId == id && s.IsActive && s.Status == CoachSlotStatus.Open && s.StartAt > now)
            .OrderBy(s => s.StartAt).Take(30).Select(s => new CoachSlotDto(s.Id, s.StartAt, s.EndAt)).ToListAsync(ct);

        var reviews = await db.CoachReviews.AsNoTracking().Where(r => r.CoachId == id && r.IsActive)
            .OrderByDescending(r => r.Id).Take(20)
            .Select(r => new { Name = r.PlayerProfile.User.Name + " " + r.PlayerProfile.User.LastName, r.PlayerProfile.AvatarUrl, r.Rating, r.Comment })
            .ToListAsync(ct);

        var isStudent = viewerProfileId is int pid
            && await db.Students.AnyAsync(s => s.CoachId == id && s.PlayerProfileId == pid && s.IsActive, ct);

        return ServiceResult<CoachDetailDto>.Success(new CoachDetailDto(
            ToCard(card), biography, isStudent, slots,
            reviews.Select(r => new ReviewDto(r.Name, r.AvatarUrl, r.Rating, r.Comment)).ToList()));
    }

    // ---------- پروفایل مربیِ خودِ کاربر ----------

    public async Task<CoachMeDto?> GetMineAsync(int userId, CancellationToken ct)
    {
        var c = await db.Coaches.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
        return c is null ? null : await ToMeAsync(c, ct);
    }

    public async Task<ServiceResult<CoachMeDto>> UpsertMineAsync(int userId, CoachUpsertDto dto, CancellationToken ct)
    {
        var coach = await db.Coaches.FirstOrDefaultAsync(c => c.UserId == userId, ct);
        if (coach is null)
        {
            coach = new Coach { UserId = userId, IsVerified = false };
            db.Coaches.Add(coach);
        }
        else if (!coach.IsActive)
            return ServiceResult<CoachMeDto>.Fail(403, "COACH_DEACTIVATED", "پروفایل مربی شما توسط پشتیبانی غیرفعال شده است");

        // ویرایش مشخصات حرفه‌ای، تأییدیه‌ی قبلی را حفظ می‌کند؛ نرخ و سابقه ادمین را دور نمی‌زند چون عمومی می‌شود
        coach.ExperienceYears = dto.ExperienceYears;
        coach.Specialization = dto.Specialization.Trim();
        coach.Biography = string.IsNullOrWhiteSpace(dto.Biography) ? null : dto.Biography.Trim();
        coach.HourlyRate = dto.HourlyRate;

        await db.SaveChangesAsync(ct);
        return ServiceResult<CoachMeDto>.Success(await ToMeAsync(coach, ct));
    }

    public async Task<ServiceResult<CoachSlotDto>> AddSlotAsync(int userId, CoachSlotInputDto dto, CancellationToken ct)
    {
        var coach = await MyActiveCoachAsync(userId, ct);
        if (coach is null) return ServiceResult<CoachSlotDto>.Fail(404, "COACH_PROFILE_REQUIRED", "ابتدا پروفایل مربی بسازید");

        var now = time.GetUtcNow().UtcDateTime;
        var (start, end) = (dto.StartAt.ToUniversalTime(), dto.EndAt.ToUniversalTime());
        if (start <= now) return ServiceResult<CoachSlotDto>.Fail(400, "SLOT_IN_PAST", "ساعت باید در آینده باشد");
        if (start > now.AddDays(MaxFutureDays)) return ServiceResult<CoachSlotDto>.Fail(400, "SLOT_TOO_FAR", $"حداکثر {MaxFutureDays} روز آینده");
        if (end - start < MinSlot || end - start > MaxSlot) return ServiceResult<CoachSlotDto>.Fail(400, "INVALID_SLOT_LENGTH", "مدت هر سانس باید بین ۳۰ دقیقه و ۴ ساعت باشد");

        var openCount = await db.CoachAvailabilities.CountAsync(s => s.CoachId == coach.Id && s.IsActive && s.EndAt > now, ct);
        if (openCount >= MaxOpenSlots) return ServiceResult<CoachSlotDto>.Fail(409, "TOO_MANY_SLOTS", "تعداد ساعت‌های فعال به سقف رسیده است");

        var overlap = await db.CoachAvailabilities.AnyAsync(s => s.CoachId == coach.Id && s.IsActive
            && s.Status != CoachSlotStatus.Cancelled && s.StartAt < end && s.EndAt > start, ct);
        if (overlap) return ServiceResult<CoachSlotDto>.Fail(409, "SLOT_OVERLAP", "این بازه با ساعت دیگری هم‌پوشانی دارد");

        var slot = new CoachAvailability { CoachId = coach.Id, StartAt = start, EndAt = end, Status = CoachSlotStatus.Open, CreatedAt = now };
        db.CoachAvailabilities.Add(slot);
        await db.SaveChangesAsync(ct);
        return ServiceResult<CoachSlotDto>.Success(new CoachSlotDto(slot.Id, slot.StartAt, slot.EndAt));
    }

    public async Task<ServiceResult<bool>> RemoveSlotAsync(int userId, int slotId, CancellationToken ct)
    {
        var coach = await MyActiveCoachAsync(userId, ct);
        if (coach is null) return ServiceResult.Fail(404, "COACH_PROFILE_REQUIRED", "ابتدا پروفایل مربی بسازید");

        var slot = await db.CoachAvailabilities.FirstOrDefaultAsync(s => s.Id == slotId && s.CoachId == coach.Id && s.IsActive, ct);
        if (slot is null) return ServiceResult.Fail(404, "SLOT_NOT_FOUND", "ساعت پیدا نشد");
        if (slot.Status == CoachSlotStatus.Reserved) return ServiceResult.Fail(409, "SLOT_RESERVED", "این ساعت رزرو شده است");

        slot.Status = CoachSlotStatus.Cancelled;
        slot.IsActive = false;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    public async Task<List<CoachStudentDto>> StudentsAsync(int userId, CancellationToken ct)
    {
        var rows = await db.Students.AsNoTracking().Where(s => s.IsActive && s.Coach.UserId == userId)
            .OrderByDescending(s => s.EnrollmentDate).Take(200)
            .Select(s => new
            {
                s.PlayerProfileId, Name = s.PlayerProfile.User.Name + " " + s.PlayerProfile.User.LastName,
                s.PlayerProfile.AvatarUrl, s.PlayerProfile.ProfileImage, s.TotalPracticeHours, s.EnrollmentDate
            }).ToListAsync(ct);
        return rows.Select(r => new CoachStudentDto(r.PlayerProfileId, r.Name, CardQueryService.Avatar(r.AvatarUrl, r.ProfileImage), r.TotalPracticeHours, r.EnrollmentDate)).ToList();
    }

    // ---------- بازیکن ----------

    public async Task<ServiceResult<bool>> EnrollAsync(int coachId, int profileId, CancellationToken ct)
    {
        var coach = await db.Coaches.FirstOrDefaultAsync(c => c.Id == coachId && c.IsActive && c.IsVerified, ct);
        if (coach is null) return ServiceResult.Fail(404, "COACH_NOT_FOUND", "مربی پیدا نشد");

        var mine = await db.PlayerProfiles.AsNoTracking().Where(p => p.Id == profileId).Select(p => p.UserId).FirstAsync(ct);
        if (mine == coach.UserId) return ServiceResult.Fail(400, "SELF_ENROLL", "نمی‌توانید دانش‌آموز خودتان باشید");

        var student = await db.Students.FirstOrDefaultAsync(s => s.CoachId == coachId && s.PlayerProfileId == profileId, ct);
        if (student is { IsActive: true }) return ServiceResult.Fail(409, "ALREADY_STUDENT", "قبلاً دانش‌آموز این مربی شده‌اید");

        if (student is null)
            db.Students.Add(new Student { CoachId = coachId, PlayerProfileId = profileId, EnrollmentDate = time.GetUtcNow().UtcDateTime });
        else
            student.IsActive = true;
        await db.SaveChangesAsync(ct);

        coach.TotalStudents = await db.Students.CountAsync(s => s.CoachId == coachId && s.IsActive, ct);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    public async Task<ServiceResult<bool>> LeaveAsync(int coachId, int profileId, CancellationToken ct)
    {
        var student = await db.Students.FirstOrDefaultAsync(s => s.CoachId == coachId && s.PlayerProfileId == profileId && s.IsActive, ct);
        if (student is null) return ServiceResult.Fail(404, "NOT_A_STUDENT", "دانش‌آموز این مربی نیستید");

        student.IsActive = false;
        await db.SaveChangesAsync(ct);

        var coach = await db.Coaches.FirstAsync(c => c.Id == coachId, ct);
        coach.TotalStudents = await db.Students.CountAsync(s => s.CoachId == coachId && s.IsActive, ct);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // فقط دانش‌آموز مربی می‌تواند امتیاز بدهد (جلوی نظر ساختگی)؛ یک نظر برای هر نفر و قابل ویرایش
    public async Task<ServiceResult<bool>> ReviewAsync(int coachId, int profileId, CoachReviewInputDto dto, CancellationToken ct)
    {
        var isStudent = await db.Students.AnyAsync(s => s.CoachId == coachId && s.PlayerProfileId == profileId && s.IsActive, ct);
        if (!isStudent) return ServiceResult.Fail(403, "NOT_A_STUDENT", "فقط دانش‌آموزان مربی می‌توانند نظر بدهند");

        var review = await db.CoachReviews.FirstOrDefaultAsync(r => r.CoachId == coachId && r.PlayerProfileId == profileId, ct);
        if (review is null)
        {
            review = new CoachReview { CoachId = coachId, PlayerProfileId = profileId };
            db.CoachReviews.Add(review);
        }
        review.Rating = dto.Rating;
        review.Comment = string.IsNullOrWhiteSpace(dto.Comment) ? null : dto.Comment.Trim();
        await db.SaveChangesAsync(ct);

        var ratings = db.CoachReviews.Where(r => r.CoachId == coachId && r.IsActive);
        var coach = await db.Coaches.FirstAsync(c => c.Id == coachId, ct);
        coach.AverageRating = Math.Round(await ratings.AverageAsync(r => (double)r.Rating, ct), 2);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Done();
    }

    // رزرو یک ساعت باز مربی. شرط Status=Open در خودِ UPDATE است تا دو نفر همزمان یک ساعت را نگیرند
    public async Task<ServiceResult<bool>> ReserveSlotAsync(int coachId, int slotId, int profileId, CancellationToken ct)
    {
        var isStudent = await db.Students.AnyAsync(s => s.CoachId == coachId && s.PlayerProfileId == profileId && s.IsActive, ct);
        if (!isStudent) return ServiceResult.Fail(403, "NOT_A_STUDENT", "ابتدا دانش‌آموز این مربی شوید");

        var now = time.GetUtcNow().UtcDateTime;
        var affected = await db.CoachAvailabilities
            .Where(s => s.Id == slotId && s.CoachId == coachId && s.IsActive && s.Status == CoachSlotStatus.Open && s.StartAt > now)
            .ExecuteUpdateAsync(u => u
                .SetProperty(s => s.Status, CoachSlotStatus.Reserved)
                .SetProperty(s => s.ReservedByPlayerProfileId, profileId), ct);

        return affected == 1 ? ServiceResult.Done() : ServiceResult.Fail(409, "SLOT_UNAVAILABLE", "این ساعت دیگر در دسترس نیست");
    }

    // ---------- کمکی‌ها ----------

    private Task<Coach?> MyActiveCoachAsync(int userId, CancellationToken ct)
        => db.Coaches.FirstOrDefaultAsync(c => c.UserId == userId && c.IsActive, ct);

    private async Task<CoachMeDto> ToMeAsync(Coach c, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var slots = await db.CoachAvailabilities.AsNoTracking()
            .Where(s => s.CoachId == c.Id && s.IsActive && s.EndAt > now).OrderBy(s => s.StartAt).Take(100)
            .Select(s => new CoachSlotDto(s.Id, s.StartAt, s.EndAt)).ToListAsync(ct);
        return new CoachMeDto(c.Id, c.ExperienceYears, c.Specialization, c.Biography, c.HourlyRate,
            c.IsVerified, c.IsActive, c.TotalStudents, c.AverageRating, slots);
    }

    private sealed record CardRow(int Id, string Name, string? AvatarUrl, List<string>? Images, string Specialization,
        int ExperienceYears, decimal HourlyRate, double AverageRating, int ReviewCount, int TotalStudents, string? CityName);

    private static CoachCardDto ToCard(CardRow r)
        => new(r.Id, r.Name, CardQueryService.Avatar(r.AvatarUrl, r.Images), r.Specialization, r.ExperienceYears,
            r.HourlyRate, r.AverageRating, r.ReviewCount, r.TotalStudents, r.CityName);

    // آواتار از پروفایل بازیکنِ همان کاربر خوانده می‌شود (مربی زیرمجموعه‌ی بازیکن است)
    private System.Linq.Expressions.Expression<Func<Coach, CardRow>> CardExpr() => c => new CardRow(
        c.Id, c.User.Name + " " + c.User.LastName,
        db.PlayerProfiles.Where(p => p.UserId == c.UserId).Select(p => p.AvatarUrl).FirstOrDefault(),
        db.PlayerProfiles.Where(p => p.UserId == c.UserId).Select(p => p.ProfileImage).FirstOrDefault(),
        c.Specialization, c.ExperienceYears, c.HourlyRate, c.AverageRating,
        c.CoachReview.Count(r => r.IsActive), c.TotalStudents, c.User.City.Name);
}
