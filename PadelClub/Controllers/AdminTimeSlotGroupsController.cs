using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Controllers;

[Route("api/admin/time-slot-groups")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminTimeSlotGroupsController(AppDbContext db, TimeProvider time) : ApiControllerBase(db)
{
    [HttpGet]
    public async Task<ActionResult<List<TimeSlotGroupDto>>> GetAll(CancellationToken ct)
    {
        var rows = await Db.TimeSlotGroups.AsNoTracking().Include(g => g.Slots)
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Id).ToListAsync(ct);
        return Ok(rows.Select(g => TimeSlotDtos.ToDto(g)).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<TimeSlotGroupDto>> CreateGroup(TimeSlotGroupUpsertDto dto, CancellationToken ct)
    {
        var title = dto.Title.Trim();
        var slug = string.IsNullOrWhiteSpace(dto.Slug) ? ToSlug(title) : dto.Slug.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(slug)) return Error(400, "INVALID_SLUG", "نامک گروه نمی‌تواند خالی باشد");
        if (!Regex.IsMatch(slug, "^[a-z0-9-]+$")) return Error(400, "INVALID_SLUG", "نامک فقط می‌تواند شامل حروف انگلیسی، عدد و خط تیره باشد");
        if (await Db.TimeSlotGroups.AnyAsync(g => g.Slug == slug, ct))
            return Error(409, "DUPLICATE_SLUG", "این نامک قبلاً ثبت شده است");
        if (dto.SortOrder < 0) return Error(400, "INVALID_SORT_ORDER", "ترتیب نمایش نامعتبر است");

        var group = new TimeSlotGroup { Title = title, Slug = slug, SortOrder = dto.SortOrder, IsActive = dto.IsActive };
        Db.TimeSlotGroups.Add(group);
        await SaveWithAuditAsync("timeslot.group.create", "TimeSlotGroup", null, null, TimeSlotDtos.ToDto(group), ct);
        return Created($"api/admin/time-slot-groups/{group.Id}", TimeSlotDtos.ToDto(group));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<TimeSlotGroupDto>> UpdateGroup(int id, TimeSlotGroupUpsertDto dto, CancellationToken ct)
    {
        var group = await Db.TimeSlotGroups.Include(g => g.Slots).FirstOrDefaultAsync(g => g.Id == id, ct);
        if (group is null) return Error(404, "NOT_FOUND", "گروه زمانی پیدا نشد");
        var slug = string.IsNullOrWhiteSpace(dto.Slug) ? group.Slug : dto.Slug.Trim().ToLowerInvariant();
        if (!Regex.IsMatch(slug, "^[a-z0-9-]+$")) return Error(400, "INVALID_SLUG", "نامک فقط می‌تواند شامل حروف انگلیسی، عدد و خط تیره باشد");
        if (await Db.TimeSlotGroups.AnyAsync(g => g.Slug == slug && g.Id != id, ct))
            return Error(409, "DUPLICATE_SLUG", "این نامک قبلاً ثبت شده است");
        if (dto.SortOrder < 0) return Error(400, "INVALID_SORT_ORDER", "ترتیب نمایش نامعتبر است");
        var old = TimeSlotDtos.ToDto(group);
        group.Title = dto.Title.Trim();
        group.Slug = slug;
        group.SortOrder = dto.SortOrder;
        group.IsActive = dto.IsActive;
        await SaveWithAuditAsync("timeslot.group.update", "TimeSlotGroup", id.ToString(), old, TimeSlotDtos.ToDto(group), ct);
        return Ok(TimeSlotDtos.ToDto(group));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteGroup(int id, CancellationToken ct)
    {
        var group = await Db.TimeSlotGroups.Include(g => g.Slots).FirstOrDefaultAsync(g => g.Id == id, ct);
        if (group is null) return Error(404, "NOT_FOUND", "گروه زمانی پیدا نشد");
        var old = TimeSlotDtos.ToDto(group);
        Db.TimeSlotGroups.Remove(group);
        await SaveWithAuditAsync("timeslot.group.delete", "TimeSlotGroup", id.ToString(), old, null, ct);
        return NoContent();
    }

    [HttpPost("{groupId:int}/slots")]
    public async Task<ActionResult<TimeSlotDto>> CreateSlot(int groupId, TimeSlotUpsertDto dto, CancellationToken ct)
    {
        var group = await Db.TimeSlotGroups.FirstOrDefaultAsync(g => g.Id == groupId, ct);
        if (group is null) return Error(404, "NOT_FOUND", "گروه زمانی پیدا نشد");
        if (!TryValidateSlot(dto, out var start, out var end, out var error))
            return Error(400, "INVALID_TIME", error);
        var startText = start.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (await Db.TimeSlots.AnyAsync(s => s.GroupId == groupId && s.Time == startText, ct))
            return Error(409, "DUPLICATE_SLOT", "این ساعت در این گروه قبلاً ثبت شده است");
        var endText = end.ToString("HH:mm", CultureInfo.InvariantCulture);
        var slot = new TimeSlot
        {
            GroupId = groupId, Time = startText, EndTime = endText,
            Label = string.IsNullOrWhiteSpace(dto.Label) ? $"{startText} تا {endText}" : dto.Label.Trim(),
            SortOrder = dto.SortOrder, IsActive = dto.IsActive
        };
        Db.TimeSlots.Add(slot);
        await SaveWithAuditAsync("timeslot.create", "TimeSlot", null, null, TimeSlotDtos.ToDto(slot), ct);
        return Created($"api/admin/time-slot-groups/{groupId}/slots/{slot.Id}", TimeSlotDtos.ToDto(slot));
    }

    [HttpPut("slots/{slotId:int}")]
    public async Task<ActionResult<TimeSlotDto>> UpdateSlot(int slotId, TimeSlotUpsertDto dto, CancellationToken ct)
    {
        var slot = await Db.TimeSlots.FirstOrDefaultAsync(s => s.Id == slotId, ct);
        if (slot is null) return Error(404, "NOT_FOUND", "اسلات زمانی پیدا نشد");
        if (!TryValidateSlot(dto, out var start, out var end, out var error))
            return Error(400, "INVALID_TIME", error);
        var startText = start.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (await Db.TimeSlots.AnyAsync(s => s.GroupId == slot.GroupId && s.Time == startText && s.Id != slotId, ct))
            return Error(409, "DUPLICATE_SLOT", "این ساعت در این گروه قبلاً ثبت شده است");
        var old = TimeSlotDtos.ToDto(slot);
        var endText = end.ToString("HH:mm", CultureInfo.InvariantCulture);
        slot.Time = startText;
        slot.EndTime = endText;
        slot.Label = string.IsNullOrWhiteSpace(dto.Label) ? $"{startText} تا {endText}" : dto.Label.Trim();
        slot.SortOrder = dto.SortOrder;
        slot.IsActive = dto.IsActive;
        await SaveWithAuditAsync("timeslot.update", "TimeSlot", slotId.ToString(), old, TimeSlotDtos.ToDto(slot), ct);
        return Ok(TimeSlotDtos.ToDto(slot));
    }

    [HttpDelete("slots/{slotId:int}")]
    public async Task<IActionResult> DeleteSlot(int slotId, CancellationToken ct)
    {
        var slot = await Db.TimeSlots.FirstOrDefaultAsync(s => s.Id == slotId, ct);
        if (slot is null) return Error(404, "NOT_FOUND", "اسلات زمانی پیدا نشد");
        var old = TimeSlotDtos.ToDto(slot);
        Db.TimeSlots.Remove(slot);
        await SaveWithAuditAsync("timeslot.delete", "TimeSlot", slotId.ToString(), old, null, ct);
        return NoContent();
    }

    [HttpPost("{groupId:int}/bulk-generate")]
    public async Task<ActionResult<BulkGenerateResultDto>> BulkGenerate(int groupId, BulkGenerateSlotsDto dto, CancellationToken ct)
    {
        var group = await Db.TimeSlotGroups.Include(g => g.Slots).FirstOrDefaultAsync(g => g.Id == groupId, ct);
        if (group is null) return Error(404, "NOT_FOUND", "گروه زمانی پیدا نشد");
        if (dto.StartHour < 0 || dto.EndHour > 24 || dto.StartHour >= dto.EndHour)
            return Error(400, "INVALID_RANGE", "بازه ساعت باید معتبر باشد و ساعت شروع کمتر از پایان باشد");

        var existing = group.Slots.Select(s => s.Time).ToHashSet(StringComparer.Ordinal);
        var created = 0;
        var skipped = 0;
        var nextOrder = group.Slots.Count == 0 ? 1 : group.Slots.Max(s => s.SortOrder) + 1;
        for (var hour = dto.StartHour; hour < dto.EndHour; hour++)
        {
            var start = $"{hour:00}:00";
            if (existing.Contains(start)) { skipped++; continue; }
            var endHour = (hour + 1) % 24;
            var end = $"{endHour:00}:00";
            var slot = new TimeSlot
            {
                GroupId = group.Id, Time = start, EndTime = end,
                Label = $"{start} تا {end}", SortOrder = nextOrder++, IsActive = true
            };
            Db.TimeSlots.Add(slot);
            group.Slots.Add(slot);
            existing.Add(start);
            created++;
        }
        await SaveWithAuditAsync("timeslot.group.bulk_generate", "TimeSlotGroup", groupId.ToString(), null,
            new { groupId, dto.StartHour, dto.EndHour, created, skipped }, ct);
        var slots = group.Slots.OrderBy(s => s.Time).Select(TimeSlotDtos.ToDto).ToList();
        return Ok(new BulkGenerateResultDto(groupId, created, skipped, slots));
    }

    private async Task SaveWithAuditAsync(string action, string entityType, string? entityId, object? oldValues,
        object? newValues, CancellationToken ct)
    {
        Db.AuditLogs.Add(AuditLogFactory.Create(CurrentUserId, action, entityType, entityId,
            oldValues is null ? null : AuditLogFactory.Json(oldValues),
            newValues is null ? null : AuditLogFactory.Json(newValues), HttpContext, time));
        await Db.SaveChangesAsync(ct);
    }

    private static bool TryValidateSlot(TimeSlotUpsertDto dto, out TimeOnly start, out TimeOnly end, out string error)
    {
        error = string.Empty;
        end = default;
        if (!TimeOnly.TryParseExact(dto.Time?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out start))
        {
            error = "ساعت شروع باید به قالب HH:mm باشد";
            return false;
        }
        if (!string.IsNullOrWhiteSpace(dto.EndTime))
        {
            if (!TimeOnly.TryParseExact(dto.EndTime.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out end))
            {
                error = "ساعت پایان باید به قالب HH:mm باشد";
                return false;
            }
            var isMidnightWrap = end == TimeOnly.MinValue && start == new TimeOnly(23, 0);
            if (end <= start && !isMidnightWrap)
            {
                error = "ساعت پایان باید بعد از ساعت شروع باشد";
                return false;
            }
        }
        else
        {
            end = start.AddHours(1);
        }
        return true;
    }

    private static string ToSlug(string title)
    {
        var slug = Regex.Replace(title.Trim().ToLowerInvariant(), @"\s+", "-");
        slug = Regex.Replace(slug, @"[^a-z0-9-]", string.Empty);
        slug = Regex.Replace(slug, @"-+", "-").Trim('-');
        return string.IsNullOrEmpty(slug) ? $"group-{Guid.NewGuid():N}"[..14] : slug;
    }
}
