using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Controllers;

// مالک باشگاه (اجاره‌دهنده): درخواست، پروفایل، داشبورد و برنامه زمانی
[Route("api/rental-owner")]
public class RentalOwnerController(AppDbContext db, RentalOwnerService owners) : ApiControllerBase(db)
{
    [HttpPost("apply")]
    public async Task<ActionResult<RentalOwnerDto>> Apply(RentalOwnerApplyDto dto, CancellationToken ct)
        => Respond(await owners.ApplyAsync(CurrentUserId, dto, ct));

    [HttpGet("me")]
    public async Task<ActionResult<RentalOwnerDto>> Me(CancellationToken ct)
        => Respond(await owners.GetMineAsync(CurrentUserId, ct));

    [HttpPut("me")]
    public async Task<ActionResult<RentalOwnerDto>> Update(RentalOwnerUpdateDto dto, CancellationToken ct)
        => Respond(await owners.UpdateAsync(CurrentUserId, dto, ct));

    [HttpGet("dashboard")]
    [Authorize(Policy = Policies.ClubManage)]
    public async Task<ActionResult<RentalOwnerDashboardDto>> Dashboard(CancellationToken ct)
        => Respond(await owners.GetDashboardAsync(CurrentUserId, ct));

    [HttpGet("schedule")]
    [Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> GetSchedule(CancellationToken ct)
    {
        var club = await MyClubQuery().FirstOrDefaultAsync(ct);
        if (club is null) return NotFound();

        var hourRows = await Db.OpeningHours.AsNoTracking()
            .Where(x => x.ClubId == club.Id && x.CourtId == null && x.IsActive)
            .OrderBy(x => x.DayOfWeek)
            .ToListAsync(ct);
        var hours = hourRows.Select(x => new WeeklyOpeningHourDto(
            (int)x.DayOfWeek,
            x.OpenTime.ToString(@"hh\:mm"),
            x.CloseTime.ToString(@"hh\:mm"),
            x.IsClosed)).ToList();

        var closureRows = await Db.ClubClosures.AsNoTracking()
            .Include(x => x.Court)
            .Where(x => x.ClubId == club.Id && x.IsActive && x.EndDate >= DateTime.UtcNow.Date.AddDays(-30))
            .OrderBy(x => x.StartDate)
            .ToListAsync(ct);
        var closures = closureRows.Select(x => new ClubClosureDto(
            x.Id,
            x.CourtId,
            (int)x.Type,
            x.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            x.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            x.OpenTime?.ToString(@"hh\:mm"),
            x.CloseTime?.ToString(@"hh\:mm"),
            x.Reason,
            x.Court?.Name)).ToList();

        var courtHourRows = await Db.OpeningHours.AsNoTracking()
            .Where(x => x.ClubId == club.Id && x.CourtId != null && x.IsActive)
            .OrderBy(x => x.CourtId).ThenBy(x => x.DayOfWeek)
            .ToListAsync(ct);
        var activeCourts = await Db.Courts.AsNoTracking()
            .Where(x => x.ClubId == club.Id && x.IsActive)
            .OrderBy(x => x.Name)
            .Select(x => new { x.Id, x.Name })
            .ToListAsync(ct);
        var normalizedClubHours = NormalizeWeeklyHours(hours);
        var courtSchedules = activeCourts.Select(court =>
        {
            var rows = courtHourRows.Where(x => x.CourtId == court.Id).ToList();
            var overrides = rows.Select(x => new WeeklyOpeningHourDto(
                (int)x.DayOfWeek,
                x.OpenTime.ToString(@"hh\:mm"),
                x.CloseTime.ToString(@"hh\:mm"),
                x.IsClosed)).ToDictionary(x => x.DayOfWeek);

            // روزهایی که برای زمین override ندارند، دقیقاً از برنامه کل باشگاه ارث می‌برند.
            var effectiveHours = normalizedClubHours
                .Select(clubHour => overrides.TryGetValue(clubHour.DayOfWeek, out var courtHour)
                    ? courtHour
                    : clubHour)
                .ToList();

            return new CourtWeeklyScheduleDto(
                court.Id,
                court.Name,
                rows.Count > 0,
                effectiveHours);
        }).ToList();

        var settings = await Db.ClubSettings.AsNoTracking().FirstOrDefaultAsync(x => x.ClubId == club.Id, ct)
            ?? new ClubSettings { ClubId = club.Id };

        return Ok(new ClubScheduleDto(
            club.Id,
            club.Name,
            settings.DefaultSlotDurationMinutes,
            settings.AdvanceBookingDays,
            settings.MinNoticeMinutes,
            NormalizeWeeklyHours(hours),
            closures,
            courtSchedules));
    }

    [HttpPut("schedule/weekly")]
    [Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> SaveWeeklySchedule(WeeklyScheduleUpsertDto dto, CancellationToken ct)
    {
        var club = await MyClubQuery().Select(x => new { x.Id }).FirstOrDefaultAsync(ct);
        if (club is null) return NotFound();

        if (dto.CourtId is int selectedCourtId && !await Db.Courts.AnyAsync(
            x => x.Id == selectedCourtId && x.ClubId == club.Id && x.IsActive, ct))
            return Error(400, "INVALID_COURT", "زمین انتخاب‌شده متعلق به این باشگاه نیست.");

        if (dto.Hours.Count != 7 || dto.Hours.Select(x => x.DayOfWeek).Distinct().Count() != 7)
            return Error(400, "INVALID_WEEKLY_SCHEDULE", "برای هر هفت روز هفته دقیقاً یک برنامه لازم است.");

        var normalized = new List<OpeningHour>(7);
        foreach (var item in dto.Hours)
        {
            if (!Enum.IsDefined(typeof(DayOfWeek), item.DayOfWeek))
                return Error(400, "INVALID_DAY", "روز هفته معتبر نیست.");

            if (!TryTime(item.OpenTime, out var open) || !TryTime(item.CloseTime, out var close))
                return Error(400, "INVALID_TIME", "ساعت شروع و پایان باید با قالب ساعت و دقیقه وارد شوند.");

            if (!item.IsClosed && open == close)
                return Error(400, "INVALID_TIME_RANGE", "ساعت شروع و پایان نمی‌توانند یکسان باشند.");

            normalized.Add(new OpeningHour
            {
                ClubId = club.Id,
                CourtId = dto.CourtId,
                DayOfWeek = (DayOfWeek)item.DayOfWeek,
                OpenTime = open,
                CloseTime = close,
                IsClosed = item.IsClosed,
                IsActive = true,
            });
        }

        var oldRows = await Db.OpeningHours
            .Where(x => x.ClubId == club.Id && x.CourtId == dto.CourtId && x.IsActive)
            .ToListAsync(ct);
        foreach (var row in oldRows) row.IsActive = false;
        Db.OpeningHours.AddRange(normalized);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("schedule/weekly/courts/{courtId:int}")]
    [Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> ResetCourtWeeklySchedule(int courtId, CancellationToken ct)
    {
        var clubId = await MyClubQuery().Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
        if (clubId is null) return NotFound();

        var belongsToClub = await Db.Courts.AnyAsync(x => x.Id == courtId && x.ClubId == clubId.Value && x.IsActive, ct);
        if (!belongsToClub) return NotFound();

        var rows = await Db.OpeningHours
            .Where(x => x.ClubId == clubId.Value && x.CourtId == courtId && x.IsActive)
            .ToListAsync(ct);
        foreach (var row in rows) row.IsActive = false;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPut("schedule/settings")]
    [Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> SaveScheduleSettings(ClubScheduleSettingsUpdateDto dto, CancellationToken ct)
    {
        var clubId = await MyClubQuery().Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
        if (clubId is null) return NotFound();

        var settings = await Db.ClubSettings.FirstOrDefaultAsync(x => x.ClubId == clubId.Value, ct);
        if (settings is null)
        {
            settings = new ClubSettings { ClubId = clubId.Value };
            Db.ClubSettings.Add(settings);
        }

        settings.DefaultSlotDurationMinutes = dto.DefaultSlotDurationMinutes;
        settings.AdvanceBookingDays = dto.AdvanceBookingDays;
        settings.MinNoticeMinutes = dto.MinNoticeMinutes;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("schedule/closures")]
    [Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> CreateClosure(ClubClosureCreateDto dto, CancellationToken ct)
    {
        var club = await MyClubQuery().Select(x => new { x.Id }).FirstOrDefaultAsync(ct);
        if (club is null) return NotFound();

        var type = (ClosureType)dto.Type;
        var start = dto.StartDate.Date;
        var end = dto.EndDate.Date;
        if (start == DateTime.MinValue || end == DateTime.MinValue || end < start)
            return Error(400, "INVALID_DATE_RANGE", "تاریخ پایان باید هم‌روز یا بعد از تاریخ شروع باشد.");
        if ((end - start).TotalDays > 366)
            return Error(400, "DATE_RANGE_TOO_LONG", "بازه تعطیلی نمی‌تواند بیشتر از یک سال باشد.");

        if (dto.CourtId is int courtId && !await Db.Courts.AnyAsync(x => x.Id == courtId && x.ClubId == club.Id && x.IsActive, ct))
            return Error(400, "INVALID_COURT", "زمین انتخاب‌شده متعلق به این باشگاه نیست.");

        var overlapsExisting = await Db.ClubClosures.AsNoTracking().AnyAsync(x =>
            x.ClubId == club.Id && x.IsActive && x.StartDate <= end && x.EndDate >= start &&
            (x.CourtId == null || dto.CourtId == null || x.CourtId == dto.CourtId), ct);
        if (overlapsExisting)
            return Error(409, "SCHEDULE_EXCEPTION_OVERLAP", "این بازه با تعطیلی یا ساعات ویژه ثبت‌شده دیگری هم‌پوشانی دارد.");

        TimeSpan? open = null;
        TimeSpan? close = null;
        if (type == ClosureType.SpecialHours)
        {
            if (!TryTime(dto.OpenTime, out var parsedOpen) || !TryTime(dto.CloseTime, out var parsedClose) || parsedOpen == parsedClose)
                return Error(400, "INVALID_SPECIAL_HOURS", "برای ساعات ویژه، ساعت شروع و پایان معتبر وارد کنید.");
            open = parsedOpen;
            close = parsedClose;
        }

        Db.ClubClosures.Add(new ClubClosure
        {
            ClubId = club.Id,
            CourtId = dto.CourtId,
            Type = type,
            StartDate = DateTime.SpecifyKind(start, DateTimeKind.Unspecified),
            EndDate = DateTime.SpecifyKind(end, DateTimeKind.Unspecified),
            OpenTime = open,
            CloseTime = close,
            Reason = string.IsNullOrWhiteSpace(dto.Reason) ? null : dto.Reason.Trim(),
        });
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("schedule/closures/{id:int}")]
    [Authorize(Policy = Policies.ClubManage)]
    public async Task<IActionResult> DeleteClosure(int id, CancellationToken ct)
    {
        var clubId = await MyClubQuery().Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
        if (clubId is null) return NotFound();

        var closure = await Db.ClubClosures.FirstOrDefaultAsync(
            x => x.Id == id && x.ClubId == clubId.Value && x.IsActive, ct);
        if (closure is null) return NotFound();
        closure.IsActive = false;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    private IQueryable<Club> MyClubQuery()
        => Db.Clubs.Where(x => x.IsActive && x.Status != ClubStatus.Archived && x.RentalOwnerProfile.UserId == CurrentUserId);

    private static IReadOnlyList<WeeklyOpeningHourDto> NormalizeWeeklyHours(List<WeeklyOpeningHourDto> hours)
    {
        var byDay = hours.GroupBy(x => x.DayOfWeek).ToDictionary(x => x.Key, x => x.OrderByDescending(row => row.IsClosed).First());
        return Enum.GetValues<DayOfWeek>().Select(day => byDay.TryGetValue((int)day, out var row)
            ? row
            : new WeeklyOpeningHourDto((int)day, "09:00:00", "23:00:00", true)).ToList();
    }

    private static bool TryTime(string? value, out TimeSpan result)
        => TimeSpan.TryParseExact(value, new[] { @"hh\:mm", @"h\:mm", @"hh\:mm\:ss" }, CultureInfo.InvariantCulture, out result);
}
