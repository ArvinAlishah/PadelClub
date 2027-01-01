using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Controllers;

[Route("api/coaches")]
public class CoachesController : ApiControllerBase
{
    private readonly TimeProvider _time;

    public CoachesController(AppDbContext db, TimeProvider time) : base(db) => _time = time;

    // ---------- عمومی ----------

    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<PagedResult<CoachCardDto>>> List(
        [FromQuery] string? q = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 12,
        CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = Db.Coaches.AsNoTracking()
            .Where(c => c.IsActive && c.IsVerified && c.User.IsActive);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(c =>
                c.Specialization.Contains(term)
                || c.User.Name.Contains(term)
                || c.User.LastName.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(c => c.AverageRating).ThenByDescending(c => c.TotalStudents).ThenBy(c => c.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(c => new
            {
                c.Id,
                c.Specialization,
                c.ExperienceYears,
                c.HourlyRate,
                c.AverageRating,
                c.TotalStudents,
                FirstName = c.User.Name,
                LastName = c.User.LastName,
                CityName = c.User.City.Name,
                ReviewCount = c.CoachReview.Count(r => r.IsActive),
                AvatarUrl = Db.PlayerProfiles.Where(pr => pr.UserId == c.UserId)
                    .Select(pr => pr.AvatarUrl).FirstOrDefault()
            })
            .ToListAsync(ct);

        var items = rows.Select(r => new CoachCardDto(
            r.Id, FullName(r.FirstName, r.LastName), r.AvatarUrl, r.Specialization, r.ExperienceYears,
            r.HourlyRate, r.AverageRating, r.ReviewCount, r.TotalStudents, r.CityName)).ToList();

        return new PagedResult<CoachCardDto>(items, total, p, size);
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<CoachDetailDto>> Get(int id, CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var viewerId = User.GetUserId();

        var coach = await Db.Coaches.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new
            {
                c.Id,
                c.UserId,
                c.IsActive,
                c.IsVerified,
                c.Specialization,
                c.ExperienceYears,
                c.Biography,
                c.HourlyRate,
                c.AverageRating,
                c.TotalStudents,
                FirstName = c.User.Name,
                LastName = c.User.LastName,
                UserActive = c.User.IsActive,
                CityName = c.User.City.Name,
                ReviewCount = c.CoachReview.Count(r => r.IsActive),
                AvatarUrl = Db.PlayerProfiles.Where(pr => pr.UserId == c.UserId)
                    .Select(pr => pr.AvatarUrl).FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);

        if (coach is null) return Error(404, "COACH_NOT_FOUND", "مربی پیدا نشد");

        var isOwner = viewerId is not null && coach.UserId == viewerId;
        if ((!coach.IsActive || !coach.IsVerified || !coach.UserActive) && !isOwner && !IsAdmin)
            return Error(404, "COACH_NOT_FOUND", "مربی پیدا نشد");

        var slots = await Db.CoachAvailabilities.AsNoTracking()
            .Where(a => a.CoachId == id && a.IsActive && a.Status == CoachSlotStatus.Open && a.EndAt > now)
            .OrderBy(a => a.StartAt)
            .Select(a => new CoachSlotDto(a.Id, a.StartAt, a.EndAt))
            .ToListAsync(ct);

        var reviews = await Db.CoachReviews.AsNoTracking()
            .Where(r => r.CoachId == id && r.IsActive)
            .OrderByDescending(r => r.Id).Take(30)
            .Select(r => new
            {
                r.Rating,
                r.Comment,
                FirstName = r.PlayerProfile.User.Name,
                LastName = r.PlayerProfile.User.LastName,
                r.PlayerProfile.AvatarUrl
            })
            .ToListAsync(ct);

        var isStudent = false;
        if (viewerId is not null)
        {
            var profileId = await Db.PlayerProfiles.AsNoTracking()
                .Where(pr => pr.UserId == viewerId).Select(pr => (int?)pr.Id).FirstOrDefaultAsync(ct);
            if (profileId is not null)
                isStudent = await Db.Students.AnyAsync(
                    s => s.CoachId == id && s.PlayerProfileId == profileId && s.IsActive, ct);
        }

        var card = new CoachCardDto(
            coach.Id, FullName(coach.FirstName, coach.LastName), coach.AvatarUrl, coach.Specialization,
            coach.ExperienceYears, coach.HourlyRate, coach.AverageRating, coach.ReviewCount,
            coach.TotalStudents, coach.CityName);

        return new CoachDetailDto(
            card,
            coach.Biography,
            isStudent,
            slots,
            reviews.Select(r => new CoachReviewDto(
                FullName(r.FirstName, r.LastName), r.AvatarUrl, r.Rating, r.Comment)).ToList());
    }

    // ---------- دانشجو: ثبت‌نام و نظر ----------

    [HttpPost("{id:int}/enroll")]
    [Authorize]
    public async Task<IActionResult> Enroll(int id, CancellationToken ct)
    {
        var coach = await Db.Coaches.FirstOrDefaultAsync(
            c => c.Id == id && c.IsActive && c.IsVerified && c.User.IsActive, ct);
        if (coach is null) return Error(404, "COACH_NOT_FOUND", "مربی پیدا نشد");

        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        if (coach.UserId == CurrentUserId)
            return Error(409, "CANNOT_ENROLL_SELF", "نمی‌توانید در کلاس خود ثبت‌نام کنید");

        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var student = await Db.Students.FirstOrDefaultAsync(
            s => s.CoachId == id && s.PlayerProfileId == profileId, ct);
        if (student is null)
        {
            Db.Students.Add(new Student
            {
                CoachId = id,
                PlayerProfileId = profileId,
                EnrollmentDate = _time.GetUtcNow().UtcDateTime,
                IsActive = true
            });
        }
        else if (!student.IsActive)
        {
            student.IsActive = true;
            student.EnrollmentDate = _time.GetUtcNow().UtcDateTime;
        }
        else
        {
            return NoContent();
        }

        try
        {
            await Db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // درخواست هم‌زمان ثبت‌نام: رکورد توسط درخواست دیگر ساخته شده است
            Db.ChangeTracker.Clear();
            if (!await Db.Students.AnyAsync(s => s.CoachId == id && s.PlayerProfileId == profileId && s.IsActive, ct))
                throw;
            coach = await Db.Coaches.FirstAsync(c => c.Id == id, ct);
        }

        coach.TotalStudents = await Db.Students.CountAsync(s => s.CoachId == id && s.IsActive, ct);
        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}/enroll")]
    [Authorize]
    public async Task<IActionResult> Unenroll(int id, CancellationToken ct)
    {
        var profileId = await Db.PlayerProfiles.AsNoTracking()
            .Where(pr => pr.UserId == CurrentUserId).Select(pr => (int?)pr.Id).FirstOrDefaultAsync(ct);
        if (profileId is null) return Error(404, "NOT_ENROLLED", "در کلاس این مربی ثبت‌نام نکرده‌اید");

        var student = await Db.Students.FirstOrDefaultAsync(
            s => s.CoachId == id && s.PlayerProfileId == profileId && s.IsActive, ct);
        if (student is null) return Error(404, "NOT_ENROLLED", "در کلاس این مربی ثبت‌نام نکرده‌اید");

        student.IsActive = false;
        await Db.SaveChangesAsync(ct);

        var coach = await Db.Coaches.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (coach is not null)
        {
            coach.TotalStudents = await Db.Students.CountAsync(s => s.CoachId == id && s.IsActive, ct);
            await Db.SaveChangesAsync(ct);
        }
        return NoContent();
    }

    [HttpPost("{id:int}/reviews")]
    [Authorize]
    public async Task<ActionResult<CoachReviewDto>> AddReview(
        int id, CoachReviewCreateDto dto, CancellationToken ct)
    {
        var coach = await Db.Coaches.FirstOrDefaultAsync(
            c => c.Id == id && c.IsActive && c.IsVerified && c.User.IsActive, ct);
        if (coach is null) return Error(404, "COACH_NOT_FOUND", "مربی پیدا نشد");

        if (dto.Rating < 1 || dto.Rating > 5)
            return Error(400, "VALIDATION_ERROR", "امتیاز باید بین ۱ تا ۵ باشد");

        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var isStudent = await Db.Students.AnyAsync(
            s => s.CoachId == id && s.PlayerProfileId == profileId && s.IsActive, ct);
        if (!isStudent)
            return Error(403, "NOT_STUDENT", "فقط هنرجویان این مربی می‌توانند نظر ثبت کنند");

        var now = _time.GetUtcNow().UtcDateTime;
        var hasCompletedSession = await Db.CoachAvailabilities.AnyAsync(
            a => a.CoachId == id && a.ReservedByPlayerProfileId == profileId
                 && a.Status == CoachSlotStatus.Reserved && a.EndAt <= now, ct);
        if (!hasCompletedSession)
            return Error(403, "NO_COMPLETED_SESSION", "برای ثبت نظر باید حداقل یک جلسه‌ی برگزارشده با این مربی داشته باشید");

        var comment = string.IsNullOrWhiteSpace(dto.Comment) ? null : dto.Comment.Trim();
        if (comment is { Length: > 2000 })
            return Error(400, "VALIDATION_ERROR", "متن نظر بیش از حد طولانی است");

        await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var review = await Db.CoachReviews.FirstOrDefaultAsync(
            r => r.CoachId == id && r.PlayerProfileId == profileId, ct);
        if (review is null)
        {
            review = new CoachReview { CoachId = id, PlayerProfileId = profileId };
            Db.CoachReviews.Add(review);
        }
        review.Rating = dto.Rating;
        review.Comment = comment;
        review.IsActive = true;
        try
        {
            await Db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Error(409, "CONCURRENT_REVIEW", "نظر هم‌زمان ثبت شد؛ دوباره تلاش کنید");
        }

        var activeRatings = await Db.CoachReviews.AsNoTracking()
            .Where(r => r.CoachId == id && r.IsActive)
            .Select(r => r.Rating).ToListAsync(ct);
        coach.AverageRating = activeRatings.Count == 0 ? 0 : activeRatings.Average();
        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new CoachReviewDto(
            await GetPlayerNameAsync(profileId, ct),
            await Db.PlayerProfiles.AsNoTracking().Where(p => p.Id == profileId)
                .Select(p => p.AvatarUrl).FirstOrDefaultAsync(ct),
            review.Rating, review.Comment);
    }

    // ---------- پروفایل مربی ----------

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<CoachMeDto>> Me(CancellationToken ct)
    {
        var coach = await Db.Coaches.AsNoTracking()
            .FirstOrDefaultAsync(c => c.UserId == CurrentUserId, ct);
        if (coach is null) return Error(404, "COACH_NOT_FOUND", "هنوز پروفایل مربی نساخته‌اید");

        var slots = await LoadMySlotsAsync(coach.Id, ct);
        return new CoachMeDto(
            coach.Id, coach.ExperienceYears, coach.Specialization, coach.Biography, coach.HourlyRate,
            coach.IsVerified, coach.IsActive, coach.TotalStudents, coach.AverageRating, slots);
    }

    [HttpPut("me")]
    [HttpPost("me")]
    [Authorize]
    public async Task<ActionResult<CoachMeDto>> UpsertMe(CoachMeUpsertDto dto, CancellationToken ct)
    {
        if (dto.ExperienceYears < 0 || dto.ExperienceYears > 60)
            return Error(400, "VALIDATION_ERROR", "سابقه باید بین ۰ تا ۶۰ سال باشد");
        if (string.IsNullOrWhiteSpace(dto.Specialization))
            return Error(400, "VALIDATION_ERROR", "تخصص را وارد کنید");
        if (dto.HourlyRate < 0 || dto.HourlyRate > 100_000_000)
            return Error(400, "VALIDATION_ERROR", "نرخ ساعتی معتبر نیست");
        if (dto.Biography is { Length: > 2000 })
            return Error(400, "VALIDATION_ERROR", "متن معرفی بیش از حد طولانی است");

        var coach = await Db.Coaches.FirstOrDefaultAsync(c => c.UserId == CurrentUserId, ct);
        if (coach is null)
        {
            coach = new Coach { UserId = CurrentUserId, IsActive = true, IsVerified = false };
            Db.Coaches.Add(coach);
        }
        coach.ExperienceYears = dto.ExperienceYears;
        coach.Specialization = dto.Specialization.Trim();
        coach.Biography = string.IsNullOrWhiteSpace(dto.Biography) ? null : dto.Biography.Trim();
        coach.HourlyRate = dto.HourlyRate;
        await Db.SaveChangesAsync(ct);

        var slots = await LoadMySlotsAsync(coach.Id, ct);
        return new CoachMeDto(
            coach.Id, coach.ExperienceYears, coach.Specialization, coach.Biography, coach.HourlyRate,
            coach.IsVerified, coach.IsActive, coach.TotalStudents, coach.AverageRating, slots);
    }

    [HttpGet("me/students")]
    [Authorize]
    public async Task<ActionResult<List<CoachStudentDto>>> MyStudents(CancellationToken ct)
    {
        var coachId = await Db.Coaches.AsNoTracking()
            .Where(c => c.UserId == CurrentUserId).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
        if (coachId is null) return Error(404, "COACH_NOT_FOUND", "هنوز پروفایل مربی نساخته‌اید");

        var rows = await Db.Students.AsNoTracking()
            .Where(s => s.CoachId == coachId && s.IsActive)
            .OrderByDescending(s => s.EnrollmentDate)
            .Select(s => new
            {
                s.PlayerProfileId,
                FirstName = s.PlayerProfile.User.Name,
                LastName = s.PlayerProfile.User.LastName,
                s.PlayerProfile.AvatarUrl,
                s.TotalPracticeHours,
                s.EnrollmentDate
            })
            .ToListAsync(ct);

        return rows.Select(s => new CoachStudentDto(
            s.PlayerProfileId, FullName(s.FirstName, s.LastName), s.AvatarUrl,
            s.TotalPracticeHours, s.EnrollmentDate)).ToList();
    }

    [HttpPost("me/slots")]
    [Authorize]
    public async Task<ActionResult<CoachSlotDto>> AddSlot(CoachSlotUpsertDto dto, CancellationToken ct)
    {
        var coach = await Db.Coaches.FirstOrDefaultAsync(c => c.UserId == CurrentUserId, ct);
        if (coach is null) return Error(404, "COACH_NOT_FOUND", "هنوز پروفایل مربی نساخته‌اید");

        var now = _time.GetUtcNow().UtcDateTime;
        if (dto.EndAt <= dto.StartAt)
            return Error(400, "INVALID_TIME", "زمان پایان باید بعد از شروع باشد");
        if (dto.StartAt <= now)
            return Error(400, "INVALID_TIME", "زمان شروع باید در آینده باشد");
        if (dto.EndAt - dto.StartAt > TimeSpan.FromHours(12))
            return Error(400, "INVALID_TIME", "مدت زمان جلسه بیش از حد مجاز است");

        var overlap = await Db.CoachAvailabilities.AnyAsync(
            a => a.CoachId == coach.Id && a.IsActive && a.Status != CoachSlotStatus.Cancelled
                && a.StartAt < dto.EndAt && a.EndAt > dto.StartAt, ct);
        if (overlap) return Error(409, "SLOT_OVERLAP", "با زمان دیگری هم‌پوشانی دارد");

        var slot = new CoachAvailability
        {
            CoachId = coach.Id,
            StartAt = dto.StartAt,
            EndAt = dto.EndAt,
            Status = CoachSlotStatus.Open,
            IsActive = true,
            CreatedAt = now
        };
        Db.CoachAvailabilities.Add(slot);
        await Db.SaveChangesAsync(ct);
        return new CoachSlotDto(slot.Id, slot.StartAt, slot.EndAt);
    }

    [HttpDelete("me/slots/{slotId:int}")]
    [Authorize]
    public async Task<IActionResult> DeleteSlot(int slotId, CancellationToken ct)
    {
        var coachId = await Db.Coaches.AsNoTracking()
            .Where(c => c.UserId == CurrentUserId).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
        if (coachId is null) return Error(404, "COACH_NOT_FOUND", "هنوز پروفایل مربی نساخته‌اید");

        var slot = await Db.CoachAvailabilities.FirstOrDefaultAsync(
            a => a.Id == slotId && a.CoachId == coachId && a.IsActive, ct);
        if (slot is null) return Error(404, "SLOT_NOT_FOUND", "زمان‌بندی پیدا نشد");
        if (slot.Status == CoachSlotStatus.Reserved)
            return Error(409, "SLOT_RESERVED", "این زمان توسط هنرجو رزرو شده و قابل حذف نیست");

        slot.Status = CoachSlotStatus.Cancelled;
        slot.IsActive = false;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/slots/{slotId:int}/reserve")]
    [Authorize]
    public async Task<ActionResult<CoachSlotDto>> ReserveSlot(int id, int slotId, CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var coach = await Db.Coaches.AsNoTracking()
            .Where(c => c.Id == id && c.IsActive && c.IsVerified && c.User.IsActive)
            .Select(c => new { c.Id, c.UserId }).FirstOrDefaultAsync(ct);
        if (coach is null) return Error(404, "COACH_NOT_FOUND", "مربی پیدا نشد");

        var profileId = await GetOrCreateMyProfileIdAsync(ct);
        var isStudent = await Db.Students.AnyAsync(
            s => s.CoachId == id && s.PlayerProfileId == profileId && s.IsActive, ct);
        if (!isStudent)
            return Error(403, "NOT_STUDENT", "برای رزرو جلسه ابتدا در کلاس مربی ثبت‌نام کنید");

        var slot = await Db.CoachAvailabilities.FirstOrDefaultAsync(
            a => a.Id == slotId && a.CoachId == id && a.IsActive, ct);
        if (slot is null) return Error(404, "SLOT_NOT_FOUND", "زمان‌بندی پیدا نشد");
        if (slot.Status != CoachSlotStatus.Open || slot.EndAt <= now)
            return Error(409, "SLOT_UNAVAILABLE", "این زمان قابل رزرو نیست");

        slot.Status = CoachSlotStatus.Reserved;
        slot.ReservedByPlayerProfileId = profileId;
        await Db.SaveChangesAsync(ct);
        return new CoachSlotDto(slot.Id, slot.StartAt, slot.EndAt);
    }

    private async Task<List<CoachSlotDto>> LoadMySlotsAsync(int coachId, CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        return await Db.CoachAvailabilities.AsNoTracking()
            .Where(a => a.CoachId == coachId && a.IsActive && a.Status != CoachSlotStatus.Cancelled && a.EndAt > now)
            .OrderBy(a => a.StartAt)
            .Select(a => new CoachSlotDto(a.Id, a.StartAt, a.EndAt))
            .ToListAsync(ct);
    }

    private async Task<string> GetPlayerNameAsync(int profileId, CancellationToken ct)
    {
        var name = await Db.PlayerProfiles.AsNoTracking()
            .Where(p => p.Id == profileId)
            .Select(p => new { p.User.Name, p.User.LastName })
            .FirstOrDefaultAsync(ct);
        return name is null ? "" : FullName(name.Name, name.LastName);
    }

    private static string FullName(string first, string last) => $"{first} {last}".Trim();
}
