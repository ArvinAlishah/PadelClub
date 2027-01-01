using System.ComponentModel.DataAnnotations;
using PadelClub.Enums;

namespace PadelClub.Dtos;

// ---------- Profile ----------
public sealed record UpdateUsernameDto(
    [property: Required(ErrorMessage = "نام کاربری الزامی است")]
    [property: RegularExpression("^[a-zA-Z0-9_]{3,30}$", ErrorMessage = "نام کاربری باید ۳ تا ۳۰ کاراکتر و فقط شامل حرف، عدد یا _ باشد")]
    string Username);

public sealed record UpdatePrivacyDto(bool IsPrivate);

public sealed record UpdatePrivacyResultDto(int ProfileId, bool IsPrivate);

public sealed record SocialAuthorDto(int ProfileId, string? Username, string DisplayName, string? AvatarUrl);

public sealed record PublicProfileDto(
    int ProfileId,
    string? Username,
    string DisplayName,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Bio,
    string? AvatarUrl,
    bool IsPrivate,
    bool IsFollowing,
    bool IsFollowedBy,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] DateTime? JoinedAt,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? FollowersCount,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? FollowingCount,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? PostsCount);

// ---------- Paging ----------
public sealed record Paged<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record PageQueryDto
{
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;

    [Range(1, 50)] public int PageSize { get; init; } = 20;

    public int Skip => (Page - 1) * PageSize;
}

// ---------- Follow ----------
public sealed record FolloweeDto(int ProfileId, string? Username, string DisplayName, string? AvatarUrl, DateTime FollowedAt);

public sealed record FollowRequestDto(int FollowId, FolloweeDto Follower, DateTime RequestedAt);

public sealed record FollowStatusDto(bool IsFollowing, bool HasPendingRequest);

// ---------- Posts ----------
public sealed record CreatePostDto(
    [property: StringLength(2200, ErrorMessage = "متن پست حداکثر ۲۲۰۰ کاراکتر است")]
    string? Caption,
    IFormFile? Image);

public sealed record UpdatePostDto(
    [property: Required(AllowEmptyStrings = false, ErrorMessage = "متن پست نمی‌تواند خالی باشد")]
    [property: StringLength(2200, ErrorMessage = "متن پست حداکثر ۲۲۰۰ کاراکتر است")]
    string Caption);

public sealed record PostDto(
    int Id,
    SocialAuthorDto Author,
    string Caption,
    string? MediaUrl,
    PostMediaType MediaType,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    int LikeCount,
    int CommentCount,
    bool IsLiked);

public sealed record PostCountDto(int ProfileId, int Count);

// ---------- Comments ----------
public sealed record CreateCommentDto(
    [property: Required(AllowEmptyStrings = false, ErrorMessage = "متن دیدگاه نمی‌تواند خالی باشد")]
    [property: StringLength(1000, MinimumLength = 1, ErrorMessage = "دیدگاه باید بین ۱ تا ۱۰۰۰ کاراکتر باشد")]
    string Content);

public sealed record CommentDto(
    int Id,
    int PostId,
    SocialAuthorDto Author,
    string Content,
    DateTime CreatedAt,
    DateTime UpdatedAt);
