using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Controllers;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

public class SocialTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private static T WithUser<T>(T controller, int userId) where T : ControllerBase
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")),
                TraceIdentifier = "test-trace"
            }
        };
        return controller;
    }

    private static IActionResult AsResult(object result)
    {
        if (result is IActionResult i) return i;
        var inner = result.GetType().GetProperty("Result")!.GetValue(result);
        return inner as IActionResult ?? Assert.IsType<IActionResult>(inner);
    }

    private static bool IsSuccess(object result)
    {
        var r = AsResult(result);
        return r is NoContentResult or OkResult or OkObjectResult or CreatedResult;
    }

    private static ObjectResult Object(object result)
        => Assert.IsType<ObjectResult>(AsResult(result));

    private static int Status(object result)
        => Object(result).StatusCode ?? 0;

    private static string ErrorCode(object result)
        => (string)Assert.IsType<ProblemDetails>(Object(result).Value).Extensions["code"]!;

    private static T Value<T>(object result)
    {
        // ActionResult<T> موفق: مقدار مستقیماً در Value است و Result برابر null
        if (result is not IActionResult && result.GetType().GetProperty("Value")!.GetValue(result) is T direct)
            return direct;
        return Assert.IsType<T>(Object(result).Value);
    }

    private static async Task<PlayerProfile> NewProfileAsync(TestAppDbContext db, string mobile)
    {
        var province = await db.Provinces.FirstOrDefaultAsync();
        var city = await db.Cities.FirstOrDefaultAsync();
        if (province is null || city is null)
        {
            province ??= new Province { Name = "Tehran" };
            city = new City { Name = "Tehran", Province = province };
            db.AddRange(province, city);
            await db.SaveChangesAsync();
        }

        var user = Seed.User(db, mobile, city, province);
        var profile = new PlayerProfile { UserId = user.Id, Status = PlayerStatusEnum.Online };
        db.PlayerProfiles.Add(profile);
        await db.SaveChangesAsync();
        return profile;
    }

    private static SocialController NewController(TestAppDbContext db, SocialProfileService profiles,
        FollowService follows, PostService posts, LikeService likes, CommentService comments, int userId)
        => WithUser(new SocialController(db, profiles, follows, posts, likes, comments), userId);

    private static (TestAppDbContext db, SocialController ctrl, PlayerProfile profile) Setup(
        TestDb fixture, SocialProfileService profiles, FollowService follows, PostService posts,
        LikeService likes, CommentService comments, string mobile)
    {
        var db = fixture.Create();
        var profile = NewProfileAsync(db, mobile).GetAwaiter().GetResult();
        var ctrl = NewController(db, profiles, follows, posts, likes, comments, profile.UserId);
        return (db, ctrl, profile);
    }

    // ---------- Profile ----------

    [Fact]
    public async Task Me_returns_own_profile_with_counts()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(Now);
        var profiles = new SocialProfileService(db, clock);
        var follows = new FollowService(db, clock);
        var posts = new PostService(db, new TempFileManager(), clock);
        var likes = new LikeService(db, clock);
        var comments = new CommentService(db, clock);

        var a = await NewProfileAsync(db, "09120000101");
        var b = await NewProfileAsync(db, "09120000102");

        await follows.FollowAsync(b.Id, a.Id); // b -> a (a has 1 follower)
        db.Posts.Add(new Post
        {
            AuthorProfileId = a.Id, Caption = "hello", MediaType = PostMediaType.None,
            CreatedAt = Now.UtcDateTime, UpdatedAt = Now.UtcDateTime, IsActive = true
        });
        await db.SaveChangesAsync();

        var ctrl = NewController(db, profiles, follows, posts, likes, comments, a.UserId);
        var dto = Value<PublicProfileDto>(await ctrl.Me(CancellationToken.None));

        Assert.Equal(a.Id, dto.ProfileId);
        Assert.Equal(1, dto.FollowersCount); // b دنبال‌کنندهٔ a است
        Assert.Equal(1, dto.PostsCount);
    }

    [Fact]
    public async Task Username_set_and_uniqueness_enforced()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(Now);
        var profiles = new SocialProfileService(db, clock);
        var follows = new FollowService(db, clock);
        var posts = new PostService(db, new TempFileManager(), clock);
        var likes = new LikeService(db, clock);
        var comments = new CommentService(db, clock);

        var a = await NewProfileAsync(db, "09120000201");
        var b = await NewProfileAsync(db, "09120000202");

        var ctrlA = NewController(db, profiles, follows, posts, likes, comments, a.UserId);
        var ctrlB = NewController(db, profiles, follows, posts, likes, comments, b.UserId);

        var set = Value<PublicProfileDto>(await ctrlA.UpdateUsername(new UpdateUsernameDto("padel_star"), CancellationToken.None));
        Assert.Equal("padel_star", set.Username);

        // نام تکراری
        var dup = await ctrlB.UpdateUsername(new UpdateUsernameDto("padel_star"), CancellationToken.None);
        Assert.Equal(409, Status(dup));
        Assert.Equal("USERNAME_TAKEN", ErrorCode(dup));

        // نام نامعتبر
        var bad = await ctrlB.UpdateUsername(new UpdateUsernameDto("a b!"), CancellationToken.None);
        Assert.Equal(400, Status(bad));

        // بازیابی با نام کاربری
        var byName = Value<PublicProfileDto>(await ctrlA.GetProfileByUsername("padel_star", CancellationToken.None));
        Assert.Equal(a.Id, byName.ProfileId);
    }

    [Fact]
    public async Task Update_other_users_username_is_ignored_ownership_by_token()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(Now);
        var profiles = new SocialProfileService(db, clock);
        var follows = new FollowService(db, clock);
        var posts = new PostService(db, new TempFileManager(), clock);
        var likes = new LikeService(db, clock);
        var comments = new CommentService(db, clock);

        var a = await NewProfileAsync(db, "09120000301");
        var b = await NewProfileAsync(db, "09120000302");

        // کنترلر b هیچ راهی برای تغییر پروفایل a ندارد؛ شناسه همیشه از توکن می‌آید
        var ctrlB = NewController(db, profiles, follows, posts, likes, comments, b.UserId);
        Value<PublicProfileDto>(await ctrlB.UpdateUsername(new UpdateUsernameDto("user_b"), CancellationToken.None));

        var aAfter = await db.PlayerProfiles.AsNoTracking().SingleAsync(p => p.Id == a.Id);
        Assert.Null(aAfter.Username);
    }

    // ---------- Follow ----------

    [Fact]
    public async Task Follow_unfollow_and_duplicate_rules()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(Now);
        var profiles = new SocialProfileService(db, clock);
        var follows = new FollowService(db, clock);
        var posts = new PostService(db, new TempFileManager(), clock);
        var likes = new LikeService(db, clock);
        var comments = new CommentService(db, clock);

        var a = await NewProfileAsync(db, "09120000401");
        var b = await NewProfileAsync(db, "09120000402");

        var ctrlA = NewController(db, profiles, follows, posts, likes, comments, a.UserId);

        // دنبال کردن خود ممنوع
        var self = await ctrlA.Follow(a.Id, CancellationToken.None);
        Assert.Equal(400, Status(self));
        Assert.Equal("SELF_FOLLOW", ErrorCode(self));

        Assert.True(IsSuccess(await ctrlA.Follow(b.Id, CancellationToken.None)));

        // تکراری ممنوع
        var dup = await ctrlA.Follow(b.Id, CancellationToken.None);
        Assert.Equal(409, Status(dup));
        Assert.Equal("ALREADY_FOLLOWING", ErrorCode(dup));

        // شمارش‌ها از دیتابیس (بدون بارگذاری کامل)
        var bView = Value<PublicProfileDto>(await ctrlA.GetProfile(b.Id, CancellationToken.None));
        Assert.Equal(1, bView.FollowersCount);
        Assert.True(bView.IsFollowing);
        Assert.False(bView.IsFollowedBy);

        var followers = Value<Paged<FolloweeDto>>(await ctrlA.Followers(new PageQueryDto { Page = 1, PageSize = 10 }, b.Id, CancellationToken.None));
        Assert.Single(followers.Items);
        Assert.Equal(1, followers.TotalCount);

        // صفحه‌بندی فالوورها
        for (var i = 3; i <= 12; i++)
        {
            var p = await NewProfileAsync(db, $"091200004{i:00}");
            await follows.FollowAsync(p.Id, b.Id);
        }
        var page2 = Value<Paged<FolloweeDto>>(await ctrlA.Followers(new PageQueryDto { Page = 2, PageSize = 10 }, b.Id, CancellationToken.None));
        Assert.Equal(1, page2.Items.Count);
        Assert.Equal(11, page2.TotalCount);

        // لغو دنبال کردن
        Assert.True(IsSuccess(await ctrlA.Unfollow(b.Id, CancellationToken.None)));
        var gone = await ctrlA.Unfollow(b.Id, CancellationToken.None);
        Assert.Equal(404, Status(gone));
    }

    [Fact]
    public async Task Private_profile_requires_follow_to_view()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(Now);
        var profiles = new SocialProfileService(db, clock);
        var follows = new FollowService(db, clock);
        var posts = new PostService(db, new TempFileManager(), clock);
        var likes = new LikeService(db, clock);
        var comments = new CommentService(db, clock);

        var a = await NewProfileAsync(db, "09120000501");
        var b = await NewProfileAsync(db, "09120000502");

        b.IsPrivate = true;
        await db.SaveChangesAsync();

        var ctrlA = NewController(db, profiles, follows, posts, likes, comments, a.UserId);

        var follow = await ctrlA.Follow(b.Id, CancellationToken.None);
        Assert.True(IsSuccess(follow));

        // درخواست در حالت Pending است؛ هنوز دنبال‌کننده محسوب نمی‌شود
        var status = Value<FollowStatusDto>(await ctrlA.FollowStatus(b.Id, CancellationToken.None));
        Assert.False(status.IsFollowing);
        Assert.True(status.HasPendingRequest);

        // پست خصوصی برای غیر دنبال‌کننده پنهان است
        db.Posts.Add(new Post
        {
            AuthorProfileId = b.Id, Caption = "secret", MediaType = PostMediaType.None,
            CreatedAt = Now.UtcDateTime, UpdatedAt = Now.UtcDateTime, IsActive = true
        });
        await db.SaveChangesAsync();
        var post = await db.Posts.AsNoTracking().SingleAsync(p => p.AuthorProfileId == b.Id);

        var denied = await ctrlA.GetPost(post.Id, CancellationToken.None);
        Assert.Equal(403, Status(denied));

        // بعد از تأیید (شبیه‌سازی توسط صاحب پروفایل)، دیده می‌شود
        var f = await db.PlayerFollows.SingleAsync(x => x.FollowerProfileId == a.Id && x.FollowingProfileId == b.Id);
        f.Status = FollowStatus.Accepted;
        await db.SaveChangesAsync();

        var ok = Value<PostDto>(await ctrlA.GetPost(post.Id, CancellationToken.None));
        Assert.Equal("secret", ok.Caption);
    }

    // ---------- Posts ----------

    [Fact]
    public async Task Create_text_and_image_post_and_validation()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(Now);
        var profiles = new SocialProfileService(db, clock);
        var follows = new FollowService(db, clock);
        var likes = new LikeService(db, clock);
        var comments = new CommentService(db, clock);
        var files = new TempFileManager();
        var posts = new PostService(db, files, clock);

        var a = await NewProfileAsync(db, "09120000601");
        var ctrlA = NewController(db, profiles, follows, posts, likes, comments, a.UserId);

        var text = Value<PostDto>(await ctrlA.CreatePost(new CreatePostDto("اولین پست", null), CancellationToken.None));
        Assert.Equal(PostMediaType.None, text.MediaType);
        Assert.Null(text.MediaUrl);

        var image = TestImageFile("post.png");
        var imagePost = Value<PostDto>(await ctrlA.CreatePost(new CreatePostDto("با تصویر", image), CancellationToken.None));
        Assert.Equal(PostMediaType.Image, imagePost.MediaType);
        Assert.NotNull(imagePost.MediaUrl);
        Assert.StartsWith("test://files/", imagePost.MediaUrl);

        // پست خالی ممنوع
        var empty = await ctrlA.CreatePost(new CreatePostDto("  ", null), CancellationToken.None);
        Assert.Equal(400, Status(empty));
    }

    [Fact]
    public async Task Post_ownership_update_and_delete()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(Now);
        var profiles = new SocialProfileService(db, clock);
        var follows = new FollowService(db, clock);
        var likes = new LikeService(db, clock);
        var comments = new CommentService(db, clock);
        var posts = new PostService(db, new TempFileManager(), clock);

        var a = await NewProfileAsync(db, "09120000701");
        var b = await NewProfileAsync(db, "09120000702");

        var ctrlA = NewController(db, profiles, follows, posts, likes, comments, a.UserId);
        var ctrlB = NewController(db, profiles, follows, posts, likes, comments, b.UserId);

        var post = Value<PostDto>(await ctrlA.CreatePost(new CreatePostDto("متن اولیه", null), CancellationToken.None));

        // ویرایش توسط غیر مالک ممنوع
        var forbidden = await ctrlB.UpdatePost(new UpdatePostDto("هک"), post.Id, CancellationToken.None);
        Assert.Equal(403, Status(forbidden));
        Assert.Equal("NOT_POST_OWNER", ErrorCode(forbidden));

        // ویرایش توسط مالک
        var updated = Value<PostDto>(await ctrlA.UpdatePost(new UpdatePostDto("متن ویرایش‌شده"), post.Id, CancellationToken.None));
        Assert.Equal("متن ویرایش‌شده", updated.Caption);

        // حذف توسط غیر مالک ممنوع
        var delForbidden = await ctrlB.DeletePost(post.Id, CancellationToken.None);
        Assert.Equal(403, Status(delForbidden));

        // حذف نرم توسط مالک
        Assert.True(IsSuccess(await ctrlA.DeletePost(post.Id, CancellationToken.None)));
        var gone = await ctrlA.GetPost(post.Id, CancellationToken.None);
        Assert.Equal(404, Status(gone));

        var count = Value<PostCountDto>(await ctrlA.PostCount(a.Id, CancellationToken.None));
        Assert.Equal(0, count.Count);
    }

    // ---------- Likes ----------

    [Fact]
    public async Task Like_unlike_and_duplicate_prevention()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(Now);
        var profiles = new SocialProfileService(db, clock);
        var follows = new FollowService(db, clock);
        var comments = new CommentService(db, clock);
        var posts = new PostService(db, new TempFileManager(), clock);
        var likes = new LikeService(db, clock);

        var a = await NewProfileAsync(db, "09120000801");
        var b = await NewProfileAsync(db, "09120000802");

        var ctrlA = NewController(db, profiles, follows, posts, likes, comments, a.UserId);
        var ctrlB = NewController(db, profiles, follows, posts, likes, comments, b.UserId);

        var post = Value<PostDto>(await ctrlA.CreatePost(new CreatePostDto("لایک من", null), CancellationToken.None));

        Assert.True(IsSuccess(await ctrlB.Like(post.Id, CancellationToken.None)));

        var dup = await ctrlB.Like(post.Id, CancellationToken.None);
        Assert.Equal(409, Status(dup));
        Assert.Equal("ALREADY_LIKED", ErrorCode(dup));

        // لایک پست ناموجود
        var missing = await ctrlB.Like(99999, CancellationToken.None);
        Assert.Equal(404, Status(missing));

        var withLike = Value<PostDto>(await ctrlA.GetPost(post.Id, CancellationToken.None));
        Assert.Equal(1, withLike.LikeCount);
        Assert.False(withLike.IsLiked); // a لایک نکرده
        Assert.True(IsSuccess(await ctrlB.Unlike(post.Id, CancellationToken.None)));

        var unlikeAgain = await ctrlB.Unlike(post.Id, CancellationToken.None);
        Assert.Equal(404, Status(unlikeAgain));

        var after = Value<PostDto>(await ctrlA.GetPost(post.Id, CancellationToken.None));
        Assert.Equal(0, after.LikeCount);
    }

    // ---------- Comments ----------

    [Fact]
    public async Task Comment_add_list_and_ownership_delete()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(Now);
        var profiles = new SocialProfileService(db, clock);
        var follows = new FollowService(db, clock);
        var likes = new LikeService(db, clock);
        var posts = new PostService(db, new TempFileManager(), clock);
        var comments = new CommentService(db, clock);

        var a = await NewProfileAsync(db, "09120000901");
        var b = await NewProfileAsync(db, "09120000902");

        var ctrlA = NewController(db, profiles, follows, posts, likes, comments, a.UserId);
        var ctrlB = NewController(db, profiles, follows, posts, likes, comments, b.UserId);

        var post = Value<PostDto>(await ctrlA.CreatePost(new CreatePostDto("دیدگاه بگذارید", null), CancellationToken.None));

        var c1 = Value<CommentDto>(await ctrlB.AddComment(new CreateCommentDto("خیلی خوب بود"), post.Id, CancellationToken.None));
        Assert.Equal("خیلی خوب بود", c1.Content);
        Assert.StartsWith("Test", c1.Author.DisplayName);

        // دیدگاه خالی ممنوع
        var empty = await ctrlB.AddComment(new CreateCommentDto("   "), post.Id, CancellationToken.None);
        Assert.Equal(400, Status(empty));

        // پست ناموجود
        var missing = await ctrlB.AddComment(new CreateCommentDto("سلام"), 99999, CancellationToken.None);
        Assert.Equal(404, Status(missing));

        // فهرست صفحه‌بندی‌شده
        var list = Value<Paged<CommentDto>>(await ctrlA.Comments(new PageQueryDto { Page = 1, PageSize = 10 }, post.Id, CancellationToken.None));
        Assert.Single(list.Items);
        Assert.Equal(1, list.TotalCount);

        // حذف توسط غیر نویسنده ممنوع
        var forbidden = await ctrlA.DeleteComment(c1.Id, CancellationToken.None);
        Assert.Equal(403, Status(forbidden));
        Assert.Equal("NOT_COMMENT_OWNER", ErrorCode(forbidden));

        // حذف توسط نویسنده
        Assert.True(IsSuccess(await ctrlB.DeleteComment(c1.Id, CancellationToken.None)));
        var after = Value<Paged<CommentDto>>(await ctrlA.Comments(new PageQueryDto { Page = 1, PageSize = 10 }, post.Id, CancellationToken.None));
        Assert.Empty(after.Items);
    }

    [Fact]
    public async Task Follow_request_accept_reject_and_ownership()
    {
        using var fixture = new TestDb();
        var db = fixture.Create();
        var clock = new FixedOffsetClock(Now);
        var profiles = new SocialProfileService(db, clock);
        var posts = new PostService(db, new TempFileManager(), clock);
        var likes = new LikeService(db, clock);
        var comments = new CommentService(db, clock);
        var follows = new FollowService(db, clock);

        var a = await NewProfileAsync(db, "09120001001");
        var b = await NewProfileAsync(db, "09120001002");
        var c = await NewProfileAsync(db, "09120001003");

        b.IsPrivate = true;
        await db.SaveChangesAsync();

        var ctrlA = NewController(db, profiles, follows, posts, likes, comments, a.UserId);
        var ctrlB = NewController(db, profiles, follows, posts, likes, comments, b.UserId);
        var ctrlC = NewController(db, profiles, follows, posts, likes, comments, c.UserId);

        db.Posts.Add(new Post
        {
            AuthorProfileId = b.Id, Caption = "خصوصی", MediaType = PostMediaType.None,
            CreatedAt = Now.UtcDateTime, UpdatedAt = Now.UtcDateTime, IsActive = true
        });
        await db.SaveChangesAsync();
        var post = await db.Posts.AsNoTracking().SingleAsync(p => p.AuthorProfileId == b.Id);

        // a درخواست دنبال کردن می‌فرستد → Pending
        Assert.True(IsSuccess(await ctrlA.Follow(b.Id, CancellationToken.None)));
        var pending = Value<FollowStatusDto>(await ctrlA.FollowStatus(b.Id, CancellationToken.None));
        Assert.True(pending.HasPendingRequest);

        // c با جعل شناسه در مسیر نمی‌تواند درخواستِ a به b را تأیید کند
        var forged = await ctrlC.AcceptFollowRequest(a.Id, CancellationToken.None);
        Assert.Equal(404, Status(forged));
        Assert.Equal("FOLLOW_REQUEST_NOT_FOUND", ErrorCode(forged));

        // تأیید درخواست توسط صاحب پروفایل
        Assert.True(IsSuccess(await ctrlB.AcceptFollowRequest(a.Id, CancellationToken.None)));
        var accepted = Value<FollowStatusDto>(await ctrlA.FollowStatus(b.Id, CancellationToken.None));
        Assert.True(accepted.IsFollowing);
        Assert.False(accepted.HasPendingRequest);

        var view = Value<PostDto>(await ctrlA.GetPost(post.Id, CancellationToken.None));
        Assert.Equal("خصوصی", view.Caption);

        // تأیید دوباره درخواستی که دیگر Pending نیست → 404
        var stale = await ctrlB.AcceptFollowRequest(a.Id, CancellationToken.None);
        Assert.Equal(404, Status(stale));

        // رد درخواست: رکورد حذف می‌شود و دسترسی از بین می‌رود
        Assert.True(IsSuccess(await ctrlA.Unfollow(b.Id, CancellationToken.None)));
        Assert.True(IsSuccess(await ctrlA.Follow(b.Id, CancellationToken.None)));
        Assert.True(IsSuccess(await ctrlB.RejectFollowRequest(a.Id, CancellationToken.None)));

        var rejected = Value<FollowStatusDto>(await ctrlA.FollowStatus(b.Id, CancellationToken.None));
        Assert.False(rejected.IsFollowing);
        Assert.False(rejected.HasPendingRequest);

        var denied = await ctrlA.GetPost(post.Id, CancellationToken.None);
        Assert.Equal(403, Status(denied));
    }

    private static IFormFile TestImageFile(string name)
    {
        // امضای PNG واقعی: ValidationFileMagic محتوای فایل را بررسی می‌کند نه پسوند را
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];
        if (name.EndsWith(".exe"))
            png = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];
        return new FormFile(new MemoryStream(png), 0, png.Length, "Image", name)
        {
            Headers = new HeaderDictionary(),
            ContentType = name.EndsWith(".exe") ? "application/octet-stream" : "image/png"
        };
    }

    private sealed class FixedOffsetClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // جایگزین سبک IFileManager برای تست؛ ذخیره‌سازی واقعی توسط FileManager در محیط واقعی انجام می‌شود
    private sealed class TempFileManager : IFileManager
    {
        public Task<string> UploadAsync(IFormFile file, string folder)
        {
            if (file is null || file.Length == 0)
                throw new ArgumentException("فایلی انتخاب نشده است");
            return Task.FromResult($"test://files/{folder}/{Guid.NewGuid():N}-{file.FileName}");
        }

        public Task<bool> DeleteAsync(string fileUrl) => Task.FromResult(true);

        public Task<string> UpdateAsync(IFormFile newFile, string oldFileUrl, string folder)
            => UploadAsync(newFile, folder);
    }
}
