using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Services;

namespace PadelClub.Controllers;

[Route("api/social")]
[EnableRateLimiting("auth")]
public class SocialController(
    AppDbContext db,
    SocialProfileService profiles,
    FollowService follows,
    PostService posts,
    LikeService likes,
    CommentService comments) : ApiControllerBase(db)
{
    // ---------- Profile ----------
    [HttpGet("me")]
    public async Task<ActionResult<PublicProfileDto>> Me(CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await profiles.GetPublicProfileAsync(me, me, ct));
    }

    [HttpGet("profiles/{id:int}")]
    public async Task<ActionResult<PublicProfileDto>> GetProfile(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await profiles.GetPublicProfileAsync(me, id, ct));
    }

    [HttpGet("profiles/username/{username}")]
    public async Task<ActionResult<PublicProfileDto>> GetProfileByUsername(string username, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await profiles.GetByUsernameAsync(me, username, ct));
    }

    [HttpPut("me/username")]
    public async Task<ActionResult<PublicProfileDto>> UpdateUsername(
        [FromBody] UpdateUsernameDto request, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await profiles.SetUsernameAsync(me, request.Username, ct));
    }

    [HttpPut("me/privacy")]
    public async Task<ActionResult<UpdatePrivacyResultDto>> UpdatePrivacy(
        [FromBody] UpdatePrivacyDto request, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await profiles.SetPrivacyAsync(me, request.IsPrivate, ct));
    }

    // ---------- Follow ----------
    [HttpPut("profiles/{id:int}/follow")]
    public async Task<IActionResult> Follow(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await follows.FollowAsync(me, id, ct));
    }

    [HttpDelete("profiles/{id:int}/follow")]
    public async Task<IActionResult> Unfollow(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await follows.UnfollowAsync(me, id, ct));
    }

    [HttpGet("profiles/{id:int}/followers")]
    public async Task<ActionResult<Paged<FolloweeDto>>> Followers(
        [FromQuery] PageQueryDto page, int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await follows.GetFollowersAsync(id, me, page, ct));
    }

    [HttpGet("profiles/{id:int}/following")]
    public async Task<ActionResult<Paged<FolloweeDto>>> Following(
        [FromQuery] PageQueryDto page, int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await follows.GetFollowingAsync(id, me, page, ct));
    }

    [HttpGet("profiles/{id:int}/follow/status")]
    public async Task<ActionResult<FollowStatusDto>> FollowStatus(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await follows.GetFollowStatusAsync(me, id, ct));
    }

    [HttpPut("profiles/{id:int}/follow/accept")]
    public async Task<IActionResult> AcceptFollowRequest(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await follows.AcceptFollowRequestAsync(me, id, ct));
    }

    [HttpDelete("profiles/{id:int}/follow/request")]
    public async Task<IActionResult> RejectFollowRequest(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await follows.RejectFollowRequestAsync(me, id, ct));
    }

    // ---------- Posts ----------
    [HttpGet("profiles/{id:int}/posts")]
    public async Task<ActionResult<Paged<PostDto>>> UserPosts(
        [FromQuery] PageQueryDto page, int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await posts.GetUserPostsAsync(id, me, page, ct));
    }

    [HttpGet("profiles/{id:int}/posts/count")]
    public async Task<ActionResult<PostCountDto>> PostCount(int id, CancellationToken ct)
    {
        return Respond(await posts.GetCountAsync(id, ct));
    }

    [HttpGet("posts/{id:int}")]
    public async Task<ActionResult<PostDto>> GetPost(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await posts.GetAsync(me, id, ct));
    }

    [HttpPost("posts")]
    public async Task<ActionResult<PostDto>> CreatePost(
        [FromForm] CreatePostDto request, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await posts.CreateAsync(me, request, ct));
    }

    [HttpPut("posts/{id:int}")]
    public async Task<ActionResult<PostDto>> UpdatePost(
        [FromBody] UpdatePostDto request, int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await posts.UpdateAsync(me, id, request, ct));
    }

    [HttpDelete("posts/{id:int}")]
    public async Task<IActionResult> DeletePost(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await posts.DeleteAsync(me, id, ct));
    }

    // ---------- Likes ----------
    [HttpPut("posts/{id:int}/like")]
    public async Task<IActionResult> Like(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await likes.LikeAsync(me, id, ct));
    }

    [HttpDelete("posts/{id:int}/like")]
    public async Task<IActionResult> Unlike(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await likes.UnlikeAsync(me, id, ct));
    }

    [HttpGet("posts/{id:int}/likes/count")]
    public async Task<ActionResult<int>> LikeCount(int id, CancellationToken ct)
    {
        return Respond(await likes.GetCountAsync(id, ct));
    }

    // ---------- Comments ----------
    [HttpPost("posts/{id:int}/comments")]
    public async Task<ActionResult<CommentDto>> AddComment(
        [FromBody] CreateCommentDto request, int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await comments.AddAsync(me, id, request, ct));
    }

    [HttpGet("posts/{id:int}/comments")]
    public async Task<ActionResult<Paged<CommentDto>>> Comments(
        [FromQuery] PageQueryDto page, int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);

        if (!await comments.CanViewPostCommentsAsync(me, id, ct))
            return Error(404, "POST_NOT_FOUND", "پست یافت نشد");

        return Respond(await comments.GetForPostAsync(id, page, ct));
    }

    [HttpDelete("comments/{id:int}")]
    public async Task<IActionResult> DeleteComment(int id, CancellationToken ct)
    {
        int me = await GetOrCreateMyProfileIdAsync(ct);
        return Respond(await comments.DeleteAsync(me, id, ct));
    }
}
