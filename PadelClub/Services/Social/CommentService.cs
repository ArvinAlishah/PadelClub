using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Services;

public class CommentService(AppDbContext db, TimeProvider clock)
{
    public async Task<ServiceResult<CommentDto>> AddAsync(
        int authorProfileId, int postId, CreateCommentDto request, CancellationToken ct = default)
    {
        string content = request.Content.Trim();
        if (content.Length == 0)
            return ServiceResult<CommentDto>.Fail(400, "EMPTY_COMMENT", "متن دیدگاه نمی‌تواند خالی باشد");

        var post = await db.Posts
            .AsNoTracking()
            .Where(p => p.Id == postId && p.IsActive)
            .Select(p => new { p.AuthorProfileId, AuthorIsPrivate = p.Author.IsPrivate, AuthorUserId = p.Author.UserId })
            .FirstOrDefaultAsync(ct);
        if (post is null)
            return ServiceResult<CommentDto>.Fail(404, "POST_NOT_FOUND", "پست یافت نشد");

        if (post.AuthorIsPrivate && post.AuthorProfileId != authorProfileId)
        {
            bool follower = await db.PlayerFollows
                .AsNoTracking()
                .AnyAsync(f => f.FollowerProfileId == authorProfileId
                    && f.FollowingProfileId == post.AuthorProfileId
                    && f.Status == Enums.FollowStatus.Accepted, ct);
            if (!follower)
                return ServiceResult<CommentDto>.Fail(403, "PRIVATE_PROFILE", "این پروفایل خصوصی است");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var comment = new PostComment
        {
            PostId = postId,
            AuthorProfileId = authorProfileId,
            Content = content,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.PostComments.Add(comment);

        // اعلان دیدگاه به نویسنده پست؛ بدون خوداعلان
        if (post.AuthorProfileId != authorProfileId)
        {
            var commenterName = await db.PlayerProfiles
                .AsNoTracking()
                .Where(p => p.Id == authorProfileId)
                .Select(p => p.User.Name)
                .FirstOrDefaultAsync(ct);
            Notifier.Add(db, post.AuthorUserId, NotificationType.PostComment,
                "دیدگاه جدید", $"{commenterName} روی پست شما دیدگاه گذاشت");
        }

        await db.SaveChangesAsync(ct);

        var dto = await ProjectCommentAsync(comment.Id, ct);
        return dto is null
            ? ServiceResult<CommentDto>.Fail(500, "COMMENT_CREATE_FAILED", "ثبت دیدگاه ناموفق بود")
            : ServiceResult<CommentDto>.Success(dto);
    }

    public async Task<ServiceResult<Paged<CommentDto>>> GetForPostAsync(
        int postId, PageQueryDto page, CancellationToken ct = default)
    {
        var post = await db.Posts
            .AsNoTracking()
            .Where(p => p.Id == postId && p.IsActive)
            .Select(p => new { p.AuthorProfileId, AuthorIsPrivate = p.Author.IsPrivate })
            .FirstOrDefaultAsync(ct);
        if (post is null)
            return ServiceResult<Paged<CommentDto>>.Fail(404, "POST_NOT_FOUND", "پست یافت نشد");

        // نکته: فیلتر نتیجه بر اساس پروفایل خصوصی نویسنده پست در کنترلر انجام می‌شود.
        var query = db.PostComments
            .AsNoTracking()
            .Where(c => c.PostId == postId && c.IsActive)
            .OrderBy(c => c.CreatedAt);

        int total = await query.CountAsync(ct);
        var items = await query
            .Skip(page.Skip).Take(page.PageSize)
            .Select(c => new CommentDto(
                c.Id,
                c.PostId,
                new SocialAuthorDto(
                    c.AuthorProfileId,
                    c.Author.Username,
                    c.Author.User.Name + " " + c.Author.User.LastName,
                    AvatarUrls.Versioned(c.Author.AvatarUrl, c.Author.AvatarUpdatedAt)),
                c.Content,
                c.CreatedAt,
                c.UpdatedAt))
            .ToListAsync(ct);

        return ServiceResult<Paged<CommentDto>>.Success(new Paged<CommentDto>(items, page.Page, page.PageSize, total));
    }

    public async Task<ServiceResult<bool>> DeleteAsync(
        int editorProfileId, int commentId, CancellationToken ct = default)
    {
        var comment = await db.PostComments
            .FirstOrDefaultAsync(c => c.Id == commentId && c.IsActive, ct);
        if (comment is null)
            return ServiceResult<bool>.Fail(404, "COMMENT_NOT_FOUND", "دیدگاه یافت نشد");

        if (comment.AuthorProfileId != editorProfileId)
            return ServiceResult<bool>.Fail(403, "NOT_COMMENT_OWNER", "فقط نویسنده می‌تواند دیدگاه را حذف کند");

        comment.IsActive = false;
        comment.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        return ServiceResult<bool>.Success(true);
    }

    public async Task<bool> CanViewPostCommentsAsync(
        int viewerProfileId, int postId, CancellationToken ct = default)
    {
        var post = await db.Posts
            .AsNoTracking()
            .Where(p => p.Id == postId && p.IsActive)
            .Select(p => new { p.AuthorProfileId, p.Author.IsPrivate })
            .FirstOrDefaultAsync(ct);
        if (post is null)
            return false;

        if (!post.IsPrivate || viewerProfileId == post.AuthorProfileId)
            return true;

        return await db.PlayerFollows
            .AsNoTracking()
            .AnyAsync(f => f.FollowerProfileId == viewerProfileId
                && f.FollowingProfileId == post.AuthorProfileId
                && f.Status == Enums.FollowStatus.Accepted, ct);
    }

    private async Task<CommentDto?> ProjectCommentAsync(int commentId, CancellationToken ct)
    {
        return await db.PostComments
            .AsNoTracking()
            .Where(c => c.Id == commentId)
            .Select(c => new CommentDto(
                c.Id,
                c.PostId,
                new SocialAuthorDto(
                    c.AuthorProfileId,
                    c.Author.Username,
                    c.Author.User.Name + " " + c.Author.User.LastName,
                    AvatarUrls.Versioned(c.Author.AvatarUrl, c.Author.AvatarUpdatedAt)),
                c.Content,
                c.CreatedAt,
                c.UpdatedAt))
            .FirstOrDefaultAsync(ct);
    }
}
