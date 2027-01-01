using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Dtos;

namespace PadelClub.Controllers;

[Route("api/time-slots")]
[AllowAnonymous]
public class TimeSlotController(AppDbContext db) : AppControllerBase
{
    [HttpGet]
    [HttpGet("groups")]
    public async Task<ActionResult<List<TimeSlotGroupDto>>> Get(CancellationToken ct)
    {
        var rows = await db.TimeSlotGroups.AsNoTracking()
            .Where(g => g.IsActive)
            .Include(g => g.Slots.Where(s => s.IsActive))
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Id)
            .ToListAsync(ct);
        return Ok(rows.Select(g => TimeSlotDtos.ToDto(g, true)).ToList());
    }
}
