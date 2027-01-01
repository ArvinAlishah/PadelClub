using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;

namespace PadelClub.Services;

public class SocialProfileService(AppDbContext db, TimeProvider clock)
{
    private static readonly Regex UsernameRegex = new("^[a-zA-Z0-9_]{3,30}$", RegexOptions.Compiled);

    public async Task<ServiceResult<PublicProfileDto>> GetPublicProfileAsync(
        int viewerProfileId, int targetProfileId, CancellationToken ct = default)
    {
        var target = await db.PlayerProfiles
            .AsNoTracking()
            .Where(p => p.Id == targetProfileId && p.IsActive)
            .Select(p => new
            {
                p.Id,
                p.Username,
                p.IsPrivate,
                p.Description,
                p.AvatarUrl,
                p.AvatarUpdatedAt,
                JoinedAt = p.User.CreatedAt,
                DisplayName = p.User.Name + " " + p.User.LastName
            })
            .FirstOrDefaultAsync(ct);
        if (target is null)
            return ServiceResult<PublicProfileDto>.Fail(404, "PROFILE_NOT_FOUND", "پروفایل یافت نشد");

        bool isFollowing = await IsFollowingAsync(viewerProfileId, targetProfileId, ct);
        bool isFollowedBy = await IsFollowingAsync(targetProfileId, viewerProfileId, ct);
        bool canSee = !target.IsPrivate || viewerProfileId == targetProfileId || isFollowing;

        if (!canSee)
            return ServiceResult<PublicProfileDto>.Success(new PublicProfileDto(
                target.Id, target.Username, target.DisplayName, null,
                AvatarUrls.Versioned(target.AvatarUrl, target.AvatarUpdatedAt), true,
                isFollowing, isFollowedBy, null, null, null, null));

        int followers = await db.PlayerFollows.CountAsync(
            f => f.FollowingProfileId == targetProfileId && f.Status == FollowStatus.Accepted, ct);
        int following = await db.PlayerFollows.CountAsync(
            f => f.FollowerProfileId == targetProfileId && f.Status == FollowStatus.Accepted, ct);
        int posts = await db.Posts.CountAsync(p => p.AuthorProfileId == targetProfileId && p.IsActive, ct);

        var dto = new PublicProfileDto(
            target.Id,
            target.Username,
            target.DisplayName,
            target.Description,
            AvatarUrls.Versioned(target.AvatarUrl, target.AvatarUpdatedAt),
            target.IsPrivate,
            isFollowing,
            isFollowedBy,
            target.JoinedAt,
            followers,
            following,
            posts);

        return ServiceResult<PublicProfileDto>.Success(dto);
    }

    public async Task<ServiceResult<PublicProfileDto>> GetByUsernameAsync(
        int viewerProfileId, string username, CancellationToken ct = default)
    {
        var profileId = await db.PlayerProfiles
            .AsNoTracking()
            .Where(p => p.Username == username && p.IsActive)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(ct);

        if (profileId is null)
            return ServiceResult<PublicProfileDto>.Fail(404, "PROFILE_NOT_FOUND", "پروفایل یافت نشد");

        return await GetPublicProfileAsync(viewerProfileId, profileId.Value, ct);
    }

    public async Task<ServiceResult<PublicProfileDto>> SetUsernameAsync(
        int profileId, string username, CancellationToken ct = default)
    {
        username = (username ?? "").Trim().ToLowerInvariant();

        if (!UsernameRegex.IsMatch(username))
            return ServiceResult<PublicProfileDto>.Fail(400, "INVALID_USERNAME", "نام کاربری باید ۳ تا ۳۰ کاراکتر و فقط شامل حرف، عدد یا _ باشد");

        bool taken = await db.PlayerProfiles
            .AsNoTracking()
            .AnyAsync(p => p.Username == username && p.Id != profileId && p.IsActive, ct);
        if (taken)
            return ServiceResult<PublicProfileDto>.Fail(409, "USERNAME_TAKEN", "این نام کاربری قبلاً گرفته شده است");

        var profile = await db.PlayerProfiles.FirstOrDefaultAsync(p => p.Id == profileId, ct);
        if (profile is null)
            return ServiceResult<PublicProfileDto>.Fail(404, "PROFILE_NOT_FOUND", "پروفایل یافت نشد");

        profile.Username = username;
        await db.SaveChangesAsync(ct);

        return await GetPublicProfileAsync(profileId, profileId, ct);
    }

    public async Task<ServiceResult<UpdatePrivacyResultDto>> SetPrivacyAsync(
        int profileId, bool isPrivate, CancellationToken ct = default)
    {
        var profile = await db.PlayerProfiles.FirstOrDefaultAsync(p => p.Id == profileId, ct);
        if (profile is null)
            return ServiceResult<UpdatePrivacyResultDto>.Fail(404, "PROFILE_NOT_FOUND", "پروفایل یافت نشد");

        profile.IsPrivate = isPrivate;
        await db.SaveChangesAsync(ct);

        return ServiceResult<UpdatePrivacyResultDto>.Success(new UpdatePrivacyResultDto(profile.Id, profile.IsPrivate));
    }

    public async Task<bool> IsFollowingAsync(int followerProfileId, int followingProfileId, CancellationToken ct = default)
    {
        if (followerProfileId == followingProfileId)
            return false;

        return await db.PlayerFollows
            .AsNoTracking()
            .AnyAsync(f => f.FollowerProfileId == followerProfileId
                && f.FollowingProfileId == followingProfileId
                && f.Status == FollowStatus.Accepted, ct);
    }
}
