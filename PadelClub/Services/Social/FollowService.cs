using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Enums;
using PadelClub.Entities;

namespace PadelClub.Services;

public class FollowService(AppDbContext db, TimeProvider clock)
{
    public async Task<ServiceResult<bool>> FollowAsync(
        int followerProfileId, int targetProfileId, CancellationToken ct = default)
    {
        if (followerProfileId == targetProfileId)
            return ServiceResult<bool>.Fail(400, "SELF_FOLLOW", "نمی‌توانید خودتان را دنبال کنید");

        bool targetExists = await db.PlayerProfiles
            .AsNoTracking()
            .AnyAsync(p => p.Id == targetProfileId && p.IsActive, ct);
        if (!targetExists)
            return ServiceResult<bool>.Fail(404, "PROFILE_NOT_FOUND", "پروفایل یافت نشد");

        bool blocked = await db.PlayerBlocks
            .AsNoTracking()
            .AnyAsync(b =>
                (b.BlockerProfileId == targetProfileId && b.BlockedProfileId == followerProfileId) ||
                (b.BlockerProfileId == followerProfileId && b.BlockedProfileId == targetProfileId), ct);
        if (blocked)
            return ServiceResult<bool>.Fail(403, "BLOCKED", "این امکان برای این پروفایل فعال نیست");

        bool targetPrivate = await db.PlayerProfiles
            .AsNoTracking()
            .Where(p => p.Id == targetProfileId)
            .Select(p => p.IsPrivate)
            .FirstAsync(ct);
        FollowStatus status = targetPrivate ? FollowStatus.Pending : FollowStatus.Accepted;

        var existing = await db.PlayerFollows
            .FirstOrDefaultAsync(f => f.FollowerProfileId == followerProfileId
                && f.FollowingProfileId == targetProfileId, ct);

        if (existing is not null)
        {
            if (existing.Status == FollowStatus.Accepted)
                return ServiceResult<bool>.Fail(409, "ALREADY_FOLLOWING", "قبلاً این پروفایل را دنبال کرده‌اید");
            if (existing.Status == FollowStatus.Pending)
                return ServiceResult<bool>.Fail(409, "REQUEST_PENDING", "درخواست قبلاً ارسال شده است");

            existing.Status = status;
            existing.CreatedAt = clock.GetUtcNow().UtcDateTime;
            existing.RespondedAt = status == FollowStatus.Accepted ? existing.CreatedAt : null;
            await db.SaveChangesAsync(ct);
            return ServiceResult<bool>.Success(true);
        }

        var follow = new PlayerFollow
        {
            FollowerProfileId = followerProfileId,
            FollowingProfileId = targetProfileId,
            Status = status,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            RespondedAt = status == FollowStatus.Accepted ? clock.GetUtcNow().UtcDateTime : null
        };
        db.PlayerFollows.Add(follow);
        await db.SaveChangesAsync(ct);

        return ServiceResult<bool>.Success(true);
    }

    public async Task<ServiceResult<bool>> UnfollowAsync(
        int followerProfileId, int targetProfileId, CancellationToken ct = default)
    {
        var follow = await db.PlayerFollows
            .FirstOrDefaultAsync(f => f.FollowerProfileId == followerProfileId
                && f.FollowingProfileId == targetProfileId, ct);
        if (follow is null)
            return ServiceResult<bool>.Fail(404, "NOT_FOLLOWING", "این پروفایل دنبال نمی‌شود");

        db.PlayerFollows.Remove(follow);
        await db.SaveChangesAsync(ct);

        return ServiceResult<bool>.Success(true);
    }

    public async Task<ServiceResult<bool>> AcceptFollowRequestAsync(
        int ownerProfileId, int followerProfileId, CancellationToken ct = default)
        => await RespondToFollowRequestAsync(ownerProfileId, followerProfileId, true, ct);

    public async Task<ServiceResult<bool>> RejectFollowRequestAsync(
        int ownerProfileId, int followerProfileId, CancellationToken ct = default)
        => await RespondToFollowRequestAsync(ownerProfileId, followerProfileId, false, ct);

    private async Task<ServiceResult<bool>> RespondToFollowRequestAsync(
        int ownerProfileId, int followerProfileId, bool accept, CancellationToken ct)
    {
        if (ownerProfileId == followerProfileId)
            return ServiceResult<bool>.Fail(400, "SELF_FOLLOW", "نمی‌توانید خودتان را دنبال کنید");

        // مالکیت: درخواست فقط وقتی پاسخ داده می‌شود که «دنبال‌شونده» همان کاربر جاری باشد
        var request = await db.PlayerFollows
            .FirstOrDefaultAsync(f => f.FollowerProfileId == followerProfileId
                && f.FollowingProfileId == ownerProfileId, ct);

        if (request is null || request.Status != FollowStatus.Pending)
            return ServiceResult<bool>.Fail(404, "FOLLOW_REQUEST_NOT_FOUND", "درخواست دنبال کردن یافت نشد");

        if (accept)
        {
            request.Status = FollowStatus.Accepted;
            request.RespondedAt = clock.GetUtcNow().UtcDateTime;
        }
        else
        {
            db.PlayerFollows.Remove(request);
        }

        await db.SaveChangesAsync(ct);

        return ServiceResult<bool>.Success(true);
    }

    public async Task<ServiceResult<Paged<FolloweeDto>>> GetFollowingAsync(
        int profileId, int viewerProfileId, PageQueryDto page, CancellationToken ct = default)
    {
        bool visible = profileId == viewerProfileId
            || await db.PlayerProfiles.AnyAsync(
                p => p.Id == profileId && (!p.IsPrivate
                    || db.PlayerFollows.Any(f => f.FollowerProfileId == viewerProfileId
                        && f.FollowingProfileId == profileId && f.Status == FollowStatus.Accepted)), ct);
        if (!visible)
            return ServiceResult<Paged<FolloweeDto>>.Fail(403, "PRIVATE_PROFILE", "این پروفایل خصوصی است");

        var query = db.PlayerFollows
            .AsNoTracking()
            .Where(f => f.FollowerProfileId == profileId && f.Status == FollowStatus.Accepted)
            .OrderByDescending(f => f.CreatedAt);

        int total = await query.CountAsync(ct);
        var followeeAvatar = await query
            .Skip(page.Skip).Take(page.PageSize)
            .Select(f => new FolloweeDto(
                f.FollowingProfileId,
                f.Following.Username,
                f.Following.User.Name + " " + f.Following.User.LastName,
                AvatarUrls.Versioned(f.Following.AvatarUrl, f.Following.AvatarUpdatedAt),
                f.CreatedAt))
            .ToListAsync(ct);

        return ServiceResult<Paged<FolloweeDto>>.Success(new Paged<FolloweeDto>(followeeAvatar, page.Page, page.PageSize, total));
    }

    public async Task<ServiceResult<Paged<FolloweeDto>>> GetFollowersAsync(
        int profileId, int viewerProfileId, PageQueryDto page, CancellationToken ct = default)
    {
        bool visible = profileId == viewerProfileId
            || await db.PlayerProfiles.AnyAsync(
                p => p.Id == profileId && (!p.IsPrivate
                    || db.PlayerFollows.Any(f => f.FollowerProfileId == viewerProfileId
                        && f.FollowingProfileId == profileId && f.Status == FollowStatus.Accepted)), ct);
        if (!visible)
            return ServiceResult<Paged<FolloweeDto>>.Fail(403, "PRIVATE_PROFILE", "این پروفایل خصوصی است");

        var query = db.PlayerFollows
            .AsNoTracking()
            .Where(f => f.FollowingProfileId == profileId && f.Status == FollowStatus.Accepted)
            .OrderByDescending(f => f.CreatedAt);

        int total = await query.CountAsync(ct);
        var followerItems = await query
            .Skip(page.Skip).Take(page.PageSize)
            .Select(f => new FolloweeDto(
                f.FollowerProfileId,
                f.Follower.Username,
                f.Follower.User.Name + " " + f.Follower.User.LastName,
                AvatarUrls.Versioned(f.Follower.AvatarUrl, f.Follower.AvatarUpdatedAt),
                f.CreatedAt))
            .ToListAsync(ct);

        return ServiceResult<Paged<FolloweeDto>>.Success(new Paged<FolloweeDto>(followerItems, page.Page, page.PageSize, total));
    }

    public async Task<ServiceResult<FollowStatusDto>> GetFollowStatusAsync(
        int viewerProfileId, int targetProfileId, CancellationToken ct = default)
    {
        if (viewerProfileId == targetProfileId)
            return ServiceResult<FollowStatusDto>.Success(new FollowStatusDto(false, false));

        bool isFollowing = await db.PlayerFollows
            .AsNoTracking()
            .AnyAsync(f => f.FollowerProfileId == viewerProfileId
                && f.FollowingProfileId == targetProfileId
                && f.Status == FollowStatus.Accepted, ct);

        bool hasPending = await db.PlayerFollows
            .AsNoTracking()
            .AnyAsync(f => f.FollowerProfileId == viewerProfileId
                && f.FollowingProfileId == targetProfileId
                && f.Status == FollowStatus.Pending, ct);

        return ServiceResult<FollowStatusDto>.Success(new FollowStatusDto(isFollowing, hasPending));
    }
}
