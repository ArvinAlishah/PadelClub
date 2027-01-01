using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;

namespace PadelClub.Controllers;

public sealed class CreateCourtBlockDto
{
    public int CourtId { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public BlockReason Reason { get; set; } = BlockReason.Other;
    [System.ComponentModel.DataAnnotations.MaxLength(300)]
    public string? Note { get; set; }
}

public record OwnerSlotDto(DateTime StartTime, DateTime EndTime, decimal Price, string Status,
    BlockReason? BlockReason, string? Note, int? BlockId);

// پر کردن دستی سانس‌ها توسط باشگاه؛ سانس مسدود برای بازیکنان قابل رزرو نیست
[Route("api/rental-owner/schedule")]
[Authorize(Policy = Policies.ClubOperations)]
public class RentalOwnerScheduleController(AppDbContext db, SlotService slots, BookingQueryService queries) : AppControllerBase
{
    [HttpGet("slots")]
    public async Task<ActionResult<List<OwnerSlotDto>>> Slots([FromQuery] int courtId, [FromQuery] DateTime date, CancellationToken ct)
    {
        var court = await FindCourtAsync(courtId, ct);
        if (court is null) return NotFound();
        if (!await queries.CanManageClubAsync(court.ClubId, CurrentUserId, IsAdmin, ct))
            return Error(403, "FORBIDDEN", "به این باشگاه دسترسی ندارید");

        var (settings, tz) = await slots.GetTimingAsync(court.ClubId, ct);
        var day = await slots.GetSlotsAsync(court, settings, tz, date.Date, ct);
        if (day.Count == 0) return new List<OwnerSlotDto>();

        var lo = day.Min(s => SlotService.ToUtc(s.StartTime));
        var hi = day.Max(s => SlotService.ToUtc(s.EndTime));
        var now = DateTime.UtcNow;

        var blocks = await db.CourtBlocks.AsNoTracking()
            .Where(b => b.CourtId == courtId && b.StartTime < hi && b.EndTime > lo)
            .ToListAsync(ct);
        var booked = await LiveBookings(courtId, lo, hi, now)
            .Select(b => new { b.CourtTimeSlot.StartTime, b.CourtTimeSlot.EndTime })
            .ToListAsync(ct);

        return day.Select(s =>
        {
            var start = SlotService.ToUtc(s.StartTime);
            var end = SlotService.ToUtc(s.EndTime);
            var block = blocks.FirstOrDefault(b => b.StartTime < end && b.EndTime > start);
            var status = block is not null ? "blocked"
                : booked.Any(b => b.StartTime < end && b.EndTime > start) ? "booked"
                : end <= now ? "unavailable"
                : "available";
            // بلاک تورنمنت از بخش تورنمنت مدیریت می‌شود و اینجا حذف‌شدنی نیست
            int? blockId = block is null || block.Reason == BlockReason.Tournament ? null : block.Id;
            return new OwnerSlotDto(s.StartTime, s.EndTime, s.Price, status, block?.Reason, block?.Note, blockId);
        }).ToList();
    }

    [HttpPost("blocks")]
    public async Task<IActionResult> Create(CreateCourtBlockDto dto, CancellationToken ct)
    {
        var court = await FindCourtAsync(dto.CourtId, ct);
        if (court is null) return NotFound();
        if (!await queries.CanManageClubAsync(court.ClubId, CurrentUserId, IsAdmin, ct))
            return Error(403, "FORBIDDEN", "به این باشگاه دسترسی ندارید");
        if (dto.Reason == BlockReason.Tournament || !Enum.IsDefined(dto.Reason))
            return Error(400, "INVALID_REASON", "دلیل انتخاب‌شده معتبر نیست");

        var start = SlotService.ToUtc(dto.StartTime);
        var end = SlotService.ToUtc(dto.EndTime);
        var now = DateTime.UtcNow;
        if (end <= start || end <= now) return Error(400, "INVALID_TIME", "این سانس گذشته یا نامعتبر است");

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (await LiveBookings(dto.CourtId, start, end, now).AnyAsync(ct))
            return Error(409, "SLOT_BOOKED", "این سانس قبلاً توسط بازیکن رزرو شده است");
        if (await db.CourtBlocks.AnyAsync(b => b.CourtId == dto.CourtId && b.StartTime < end && b.EndTime > start, ct))
            return Error(409, "SLOT_BLOCKED", "این سانس قبلاً پر شده است");

        db.CourtBlocks.Add(new CourtBlock
        {
            CourtId = dto.CourtId, StartTime = start, EndTime = end, Reason = dto.Reason,
            Note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim(),
            CreatedByUserId = CurrentUserId, CreatedAt = now
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [HttpDelete("blocks/{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var block = await db.CourtBlocks.Include(b => b.Court).FirstOrDefaultAsync(b => b.Id == id, ct);
        if (block is null) return NotFound();
        if (!await queries.CanManageClubAsync(block.Court.ClubId, CurrentUserId, IsAdmin, ct))
            return Error(403, "FORBIDDEN", "به این باشگاه دسترسی ندارید");
        if (block.Reason == BlockReason.Tournament)
            return Error(409, "TOURNAMENT_BLOCK", "این سانس متعلق به تورنمنت است");

        db.CourtBlocks.Remove(block);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private Task<CourtInfo?> FindCourtAsync(int courtId, CancellationToken ct)
        => db.Courts.AsNoTracking()
            .Where(c => c.Id == courtId && c.IsActive)
            .Select(c => new CourtInfo(c.Id, c.ClubId, c.Name, c.HourlyRate, c.MinimumBookingPayment))
            .FirstOrDefaultAsync(ct);

    private IQueryable<CourtBooking> LiveBookings(int courtId, DateTime start, DateTime end, DateTime now)
        => db.CourtBookings.AsNoTracking().Where(b => b.CourtTimeSlot.CourtId == courtId
            && b.CourtTimeSlot.StartTime < end && b.CourtTimeSlot.EndTime > start
            && ((b.Status == CourtBookingStatus.PendingPayment && b.HoldExpiresAt > now)
                || SlotService.LiveWhenConfirmed.Contains(b.Status)));
}
