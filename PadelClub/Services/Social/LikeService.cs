using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Services;

public class LikeService(AppDbContext db, TimeProvider clock)
{
    public async Task<ServiceResult<bool>> LikeAsync(
        int profileId, int postId, CancellationToken ct = default)
    {
        var post = await db.Posts
            .AsNoTracking()
            .Where(p => p.Id == postId && p.IsActive)
            .Select(p => new { p.AuthorProfileId, AuthorIsPrivate = p.Author.IsPrivate, AuthorUserId = p.Author.UserId })
            .FirstOrDefaultAsync(ct);
        if (post is null)
            return ServiceResult<bool>.Fail(404, "POST_NOT_FOUND", "پست یافت نشد");

        if (post.AuthorIsPrivate && post.AuthorProfileId != profileId)
        {
            bool follower = await db.PlayerFollows
                .AsNoTracking()
                .AnyAsync(f => f.FollowerProfileId == profileId
                    && f.FollowingProfileId == post.AuthorProfileId
                    && f.Status == Enums.FollowStatus.Accepted, ct);
            if (!follower)
                return ServiceResult<bool>.Fail(403, "PRIVATE_PROFILE", "این پروفایل خصوصی است");
        }

        bool exists = await db.PostLikes
            .AsNoTracking()
            .AnyAsync(l => l.PostId == postId && l.AuthorProfileId == profileId, ct);
        if (exists)
            return ServiceResult<bool>.Fail(409, "ALREADY_LIKED", "این پست قبلاً لایک شده است");

        db.PostLikes.Add(new PostLike
        {
            PostId = postId,
            AuthorProfileId = profileId,
            CreatedAt = clock.GetUtcNow().UtcDateTime
        });

        // اعلان لایک به نویسنده پست؛ بدون خوداعلان
        if (post.AuthorProfileId != profileId)
        {
            var likerName = await db.PlayerProfiles
                .AsNoTracking()
                .Where(p => p.Id == profileId)
                .Select(p => p.User.Name)
                .FirstOrDefaultAsync(ct);
            Notifier.Add(db, post.AuthorUserId, NotificationType.PostLike,
                "لایک جدید", $"{likerName} پست شما را لایک کرد");
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // رخداد همزمان: محدودیت یکتا (PostId, AuthorProfileId)
            return ServiceResult<bool>.Fail(409, "ALREADY_LIKED", "این پست قبلاً لایک شده است");
        }

        return ServiceResult<bool>.Success(true);
    }

    public async Task<ServiceResult<bool>> UnlikeAsync(
        int profileId, int postId, CancellationToken ct = default)
    {
        var like = await db.PostLikes
            .FirstOrDefaultAsync(l => l.PostId == postId && l.AuthorProfileId == profileId, ct);
        if (like is null)
            return ServiceResult<bool>.Fail(404, "LIKE_NOT_FOUND", "این پست لایک نشده است");

        db.PostLikes.Remove(like);
        await db.SaveChangesAsync(ct);

        return ServiceResult<bool>.Success(true);
    }

    public async Task<ServiceResult<int>> GetCountAsync(int postId, CancellationToken ct = default)
    {
        bool exists = await db.Posts
            .AsNoTracking()
            .AnyAsync(p => p.Id == postId && p.IsActive, ct);
        if (!exists)
            return ServiceResult<int>.Fail(404, "POST_NOT_FOUND", "پست یافت نشد");

        int count = await db.PostLikes
            .AsNoTracking()
            .CountAsync(l => l.PostId == postId && l.IsActive, ct);

        return ServiceResult<int>.Success(count);
    }
}
