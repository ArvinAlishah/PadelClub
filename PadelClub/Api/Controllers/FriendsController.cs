using PadelClub.Api;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelPlatform.Domain.Entities;
using PadelPlatform.Domain.Enums;

namespace PadelClub.Controllers;

public record FriendDto(int PlayerProfileId, string Name, string? AvatarUrl, PlayerSkillLevel? SkillLevel);
public record FriendRequestDto(int Id, FriendDto Player, bool IsIncoming);

public sealed class FriendRequestCreateDto
{
    public int PlayerProfileId { get; set; }
}

[Route("api/friends")]
public class FriendsController : ApiControllerBase
{
    public FriendsController(AppDbContext db) : base(db) { }

    // جفت بازیکنان همیشه با شناسه کوچک‌تر در Player1 ذخیره می‌شود (یک ردیف برای هر جفت)
    private static (int p1, int p2) Order(int a, int b) => a < b ? (a, b) : (b, a);

    // ---------- لیست دوستان ----------
    [HttpGet]
    public async Task<List<FriendDto>> List(CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var rows = await Db.PlayerFriendships.AsNoTracking()
            .Where(f => f.Status == FriendshipStatus.Accepted && (f.Player1ProfileId == me || f.Player2ProfileId == me))
            .Select(f => f.Player1ProfileId == me ? f.Player2 : f.Player1)
            .Select(p => new FriendDto(p.Id, p.User.Name + " " + p.User.LastName, p.AvatarUrl, p.SkillLevel))
            .ToListAsync(ct);
        return rows.OrderBy(r => r.Name).ToList();
    }

    // ---------- درخواست‌های در انتظار (ورودی و خروجی) ----------
    [HttpGet("requests")]
    public async Task<List<FriendRequestDto>> Requests(CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        return await Db.PlayerFriendships.AsNoTracking()
            .Where(f => f.Status == FriendshipStatus.Pending && (f.Player1ProfileId == me || f.Player2ProfileId == me))
            .Select(f => new FriendRequestDto(f.Id,
                new FriendDto(
                    (f.Player1ProfileId == me ? f.Player2 : f.Player1).Id,
                    (f.Player1ProfileId == me ? f.Player2 : f.Player1).User.Name + " " + (f.Player1ProfileId == me ? f.Player2 : f.Player1).User.LastName,
                    (f.Player1ProfileId == me ? f.Player2 : f.Player1).AvatarUrl,
                    (f.Player1ProfileId == me ? f.Player2 : f.Player1).SkillLevel),
                f.RequestedByPlayerProfileId != me))
            .ToListAsync(ct);
    }

    // ---------- ارسال درخواست ----------
    [HttpPost("requests")]
    public async Task<IActionResult> Send(FriendRequestCreateDto dto, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var target = dto.PlayerProfileId;

        if (target == me) return Error(400, "SELF_REQUEST", "نمی‌توانید به خودتان درخواست بدهید");
        if (!await Db.PlayerProfiles.AnyAsync(p => p.Id == target && p.IsActive, ct)) return NotFound();

        // وجود بلاک در هر دو جهت
        var blocked = await Db.PlayerBlocks.AnyAsync(b =>
            (b.BlockerProfileId == me && b.BlockedProfileId == target) ||
            (b.BlockerProfileId == target && b.BlockedProfileId == me), ct);
        if (blocked) return Error(403, "BLOCKED", "ارسال درخواست ممکن نیست");

        var (p1, p2) = Order(me, target);
        var row = await Db.PlayerFriendships.FirstOrDefaultAsync(f => f.Player1ProfileId == p1 && f.Player2ProfileId == p2, ct);

        if (row is null)
        {
            row = new PlayerFriendship { Player1ProfileId = p1, Player2ProfileId = p2 };
            Db.PlayerFriendships.Add(row);
        }
        else if (row.Status == FriendshipStatus.Accepted)
            return Error(409, "ALREADY_FRIENDS", "شما قبلاً دوست هستید");
        else if (row.Status == FriendshipStatus.Pending)
            return Error(409, "REQUEST_PENDING", "درخواست قبلاً ارسال شده است");

        // ردیف قدیمی (رد/لغو/حذف‌شده) دوباره استفاده می‌شود
        row.Status = FriendshipStatus.Pending;
        row.RequestedByPlayerProfileId = me;
        row.RespondedAt = null;

        await Db.SaveChangesAsync(ct);
        return Ok(new { id = row.Id });
    }

    // ---------- پذیرش / رد (فقط گیرنده) ----------
    [HttpPost("requests/{id:int}/accept")]
    public Task<IActionResult> Accept(int id, CancellationToken ct) => RespondAsync(id, FriendshipStatus.Accepted, ct);

    [HttpPost("requests/{id:int}/reject")]
    public Task<IActionResult> Reject(int id, CancellationToken ct) => RespondAsync(id, FriendshipStatus.Rejected, ct);

    private async Task<IActionResult> RespondAsync(int id, FriendshipStatus to, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var row = await Db.PlayerFriendships.FirstOrDefaultAsync(f => f.Id == id
            && f.Status == FriendshipStatus.Pending && (f.Player1ProfileId == me || f.Player2ProfileId == me), ct);
        if (row is null) return NotFound();
        if (row.RequestedByPlayerProfileId == me)
            return Error(403, "FORBIDDEN", "فرستنده نمی‌تواند درخواست خودش را پاسخ دهد");

        row.Status = to;
        row.RespondedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- لغو درخواست توسط فرستنده ----------
    [HttpDelete("requests/{id:int}")]
    public async Task<IActionResult> CancelRequest(int id, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var row = await Db.PlayerFriendships.FirstOrDefaultAsync(f => f.Id == id
            && f.Status == FriendshipStatus.Pending && f.RequestedByPlayerProfileId == me, ct);
        if (row is null) return NotFound();

        row.Status = FriendshipStatus.Cancelled;
        row.RespondedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- حذف دوست ----------
    [HttpDelete("{playerProfileId:int}")]
    public async Task<IActionResult> Remove(int playerProfileId, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var (p1, p2) = Order(me, playerProfileId);
        var row = await Db.PlayerFriendships.FirstOrDefaultAsync(f => f.Player1ProfileId == p1
            && f.Player2ProfileId == p2 && f.Status == FriendshipStatus.Accepted, ct);
        if (row is null) return NotFound();

        row.Status = FriendshipStatus.Removed;
        row.RespondedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- بلاک ----------
    [HttpGet("blocks")]
    public async Task<List<FriendDto>> Blocks(CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        return await Db.PlayerBlocks.AsNoTracking().Where(b => b.BlockerProfileId == me)
            .Select(b => new FriendDto(b.Blocked.Id, b.Blocked.User.Name + " " + b.Blocked.User.LastName,
                b.Blocked.AvatarUrl, b.Blocked.SkillLevel))
            .ToListAsync(ct);
    }

    [HttpPost("blocks/{playerProfileId:int}")]
    public async Task<IActionResult> Block(int playerProfileId, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        if (playerProfileId == me) return Error(400, "SELF_BLOCK", "نمی‌توانید خودتان را بلاک کنید");
        if (!await Db.PlayerProfiles.AnyAsync(p => p.Id == playerProfileId && p.IsActive, ct)) return NotFound();

        if (await Db.PlayerBlocks.AnyAsync(b => b.BlockerProfileId == me && b.BlockedProfileId == playerProfileId, ct))
            return NoContent();

        Db.PlayerBlocks.Add(new PlayerBlock { BlockerProfileId = me, BlockedProfileId = playerProfileId });

        // بلاک‌کردن دوستی یا درخواست جاری را پایان می‌دهد
        var (p1, p2) = Order(me, playerProfileId);
        var friendship = await Db.PlayerFriendships.FirstOrDefaultAsync(f => f.Player1ProfileId == p1 && f.Player2ProfileId == p2, ct);
        if (friendship is not null)
        {
            if (friendship.Status == FriendshipStatus.Accepted) friendship.Status = FriendshipStatus.Removed;
            else if (friendship.Status == FriendshipStatus.Pending) friendship.Status = FriendshipStatus.Cancelled;
            friendship.RespondedAt = DateTime.UtcNow;
        }

        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("blocks/{playerProfileId:int}")]
    public async Task<IActionResult> Unblock(int playerProfileId, CancellationToken ct)
    {
        var me = await GetOrCreateMyProfileIdAsync(ct);
        var block = await Db.PlayerBlocks.FirstOrDefaultAsync(b => b.BlockerProfileId == me && b.BlockedProfileId == playerProfileId, ct);
        if (block is null) return NotFound();

        Db.PlayerBlocks.Remove(block);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }
}
