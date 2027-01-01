using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Enums;
using PadelClub.Entities;

namespace PadelClub.Services;

public class PostService(AppDbContext db, IFileManager files, TimeProvider clock)
{
    public async Task<ServiceResult<PostDto>> CreateAsync(
        int authorProfileId, CreatePostDto request, CancellationToken ct = default)
    {
        string? caption = request.Caption?.Trim();
        bool hasImage = request.Image is { Length: > 0 };

        if (!hasImage && string.IsNullOrWhiteSpace(caption))
            return ServiceResult<PostDto>.Fail(400, "CAPTION_REQUIRED", "متن پست نمی‌تواند خالی باشد");

        string? mediaUrl = null;
        PostMediaType mediaType = PostMediaType.None;

        if (hasImage)
        {
            try
            {
                mediaUrl = await files.UploadAsync(request.Image!, "posts");
                mediaType = PostMediaType.Image;
            }
            catch (ArgumentException e)
            {
                return ServiceResult<PostDto>.Fail(400, "INVALID_IMAGE", e.Message);
            }
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var post = new Post
        {
            AuthorProfileId = authorProfileId,
            Caption = caption ?? string.Empty,
            MediaUrl = mediaUrl,
            MediaType = mediaType,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Posts.Add(post);
        await db.SaveChangesAsync(ct);

        var dto = await ProjectPostAsync(post.Id, authorProfileId, ct);
        return dto is null
            ? ServiceResult<PostDto>.Fail(500, "POST_CREATE_FAILED", "ایجاد پست ناموفق بود")
            : ServiceResult<PostDto>.Success(dto);
    }

    public async Task<ServiceResult<PostDto>?> GetAsync(
        int viewerProfileId, int postId, CancellationToken ct = default)
    {
        var post = await db.Posts
            .AsNoTracking()
            .Where(p => p.Id == postId && p.IsActive)
            .Select(p => new { p.AuthorProfileId, AuthorIsPrivate = p.Author.IsPrivate })
            .FirstOrDefaultAsync(ct);
        if (post is null)
            return ServiceResult<PostDto>.Fail(404, "POST_NOT_FOUND", "پست یافت نشد");

        if (!await CanViewAuthorContentAsync(viewerProfileId, post.AuthorProfileId, post.AuthorIsPrivate, ct))
            return ServiceResult<PostDto>.Fail(403, "PRIVATE_PROFILE", "این پروفایل خصوصی است");

        var dto = await ProjectPostAsync(postId, viewerProfileId, ct);
        return dto is null
            ? ServiceResult<PostDto>.Fail(404, "POST_NOT_FOUND", "پست یافت نشد")
            : ServiceResult<PostDto>.Success(dto);
    }

    public async Task<ServiceResult<Paged<PostDto>>> GetUserPostsAsync(
        int authorProfileId, int viewerProfileId, PageQueryDto page, CancellationToken ct = default)
    {
        var author = await db.PlayerProfiles
            .AsNoTracking()
            .Where(p => p.Id == authorProfileId && p.IsActive)
            .Select(p => new { p.IsPrivate })
            .FirstOrDefaultAsync(ct);
        if (author is null)
            return ServiceResult<Paged<PostDto>>.Fail(404, "PROFILE_NOT_FOUND", "پروفایل یافت نشد");

        if (!await CanViewAuthorContentAsync(viewerProfileId, authorProfileId, author.IsPrivate, ct))
            return ServiceResult<Paged<PostDto>>.Fail(403, "PRIVATE_PROFILE", "این پروفایل خصوصی است");

        var query = db.Posts
            .AsNoTracking()
            .Where(p => p.AuthorProfileId == authorProfileId && p.IsActive)
            .OrderByDescending(p => p.CreatedAt);

        int total = await query.CountAsync(ct);
        var items = await ProjectPostPageAsync(query, viewerProfileId, page, ct);

        return ServiceResult<Paged<PostDto>>.Success(new Paged<PostDto>(items, page.Page, page.PageSize, total));
    }

    public async Task<ServiceResult<PostDto>> UpdateAsync(
        int editorProfileId, int postId, UpdatePostDto request, CancellationToken ct = default)
    {
        var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == postId && p.IsActive, ct);
        if (post is null)
            return ServiceResult<PostDto>.Fail(404, "POST_NOT_FOUND", "پست یافت نشد");

        if (post.AuthorProfileId != editorProfileId)
            return ServiceResult<PostDto>.Fail(403, "NOT_POST_OWNER", "فقط نویسنده می‌تواند پست را ویرایش کند");

        post.Caption = request.Caption.Trim();
        post.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        var dto = await ProjectPostAsync(postId, editorProfileId, ct);
        return dto is null
            ? ServiceResult<PostDto>.Fail(404, "POST_NOT_FOUND", "پست یافت نشد")
            : ServiceResult<PostDto>.Success(dto);
    }

    public async Task<ServiceResult<bool>> DeleteAsync(
        int editorProfileId, int postId, CancellationToken ct = default)
    {
        var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == postId && p.IsActive, ct);
        if (post is null)
            return ServiceResult<bool>.Fail(404, "POST_NOT_FOUND", "پست یافت نشد");

        if (post.AuthorProfileId != editorProfileId)
            return ServiceResult<bool>.Fail(403, "NOT_POST_OWNER", "فقط نویسنده می‌تواند پست را حذف کند");

        post.IsActive = false;
        post.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        return ServiceResult<bool>.Success(true);
    }

    public async Task<ServiceResult<PostCountDto>> GetCountAsync(
        int profileId, CancellationToken ct = default)
    {
        bool exists = await db.PlayerProfiles
            .AsNoTracking()
            .AnyAsync(p => p.Id == profileId && p.IsActive, ct);
        if (!exists)
            return ServiceResult<PostCountDto>.Fail(404, "PROFILE_NOT_FOUND", "پروفایل یافت نشد");

        int count = await db.Posts
            .AsNoTracking()
            .CountAsync(p => p.AuthorProfileId == profileId && p.IsActive, ct);

        return ServiceResult<PostCountDto>.Success(new PostCountDto(profileId, count));
    }

    private async Task<bool> CanViewAuthorContentAsync(
        int viewerProfileId, int authorProfileId, bool authorIsPrivate, CancellationToken ct)
    {
        if (!authorIsPrivate || viewerProfileId == authorProfileId)
            return true;

        return await db.PlayerFollows
            .AsNoTracking()
            .AnyAsync(f => f.FollowerProfileId == viewerProfileId
                && f.FollowingProfileId == authorProfileId
                && f.Status == FollowStatus.Accepted, ct);
    }

    private async Task<PostDto?> ProjectPostAsync(int postId, int viewerProfileId, CancellationToken ct)
    {
        var query = db.Posts.AsNoTracking().Where(p => p.Id == postId && p.IsActive);
        var items = await ProjectPostCoreAsync(query, viewerProfileId, ct);
        return items.Count == 0 ? null : items[0];
    }

    private async Task<List<PostDto>> ProjectPostPageAsync(
        IQueryable<Post> query, int viewerProfileId, PageQueryDto page, CancellationToken ct)
    {
        var paged = query.Skip(page.Skip).Take(page.PageSize);
        return await ProjectPostCoreAsync(paged, viewerProfileId, ct);
    }

    private async Task<List<PostDto>> ProjectPostCoreAsync(
        IQueryable<Post> query, int viewerProfileId, CancellationToken ct)
    {
        var items = await query
            .Select(p => new
            {
                p.Id,
                p.Caption,
                p.MediaUrl,
                p.MediaType,
                p.CreatedAt,
                p.UpdatedAt,
                AuthorProfileId = p.AuthorProfileId,
                AuthorUsername = p.Author.Username,
                AuthorDisplayName = p.Author.User.Name + " " + p.Author.User.LastName,
                AuthorAvatarUrl = p.Author.AvatarUrl,
                AuthorAvatarUpdatedAt = p.Author.AvatarUpdatedAt,
                LikeCount = db.PostLikes.Count(l => l.PostId == p.Id && l.IsActive),
                CommentCount = db.PostComments.Count(c => c.PostId == p.Id && c.IsActive),
                IsLiked = db.PostLikes.Any(l => l.PostId == p.Id
                    && l.AuthorProfileId == viewerProfileId && l.IsActive)
            })
            .ToListAsync(ct);

        var posts = items.Select(x => new PostDto(
            x.Id,
            new SocialAuthorDto(
                x.AuthorProfileId,
                x.AuthorUsername,
                x.AuthorDisplayName,
                AvatarUrls.Versioned(x.AuthorAvatarUrl, x.AuthorAvatarUpdatedAt)),
            x.Caption,
            x.MediaUrl,
            x.MediaType,
            x.CreatedAt,
            x.UpdatedAt,
            x.LikeCount,
            x.CommentCount,
            x.IsLiked)).ToList();

        return posts;
    }
}
