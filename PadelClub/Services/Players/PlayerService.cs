using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

// کارت عمومی بازیکن: امتیاز، تعداد بازی و برچسب‌هایی که هم‌بازی‌ها داده‌اند
public class PlayerService(AppDbContext db)
{
    public async Task<ServiceResult<PlayerCardDto>> GetCardAsync(int playerProfileId, CancellationToken ct)
    {
        var p = await db.PlayerProfiles.AsNoTracking().Where(x => x.Id == playerProfileId && x.IsActive)
            .Select(x => new { x.Id, Name = x.User.Name + " " + x.User.LastName, x.AvatarUrl,
                x.AvatarUpdatedAt, x.ProfileImage, x.SkillLevel, x.RatingAverage, x.RatingCount })
            .FirstOrDefaultAsync(ct);
        if (p is null) return ServiceResult<PlayerCardDto>.Fail(404, "PLAYER_NOT_FOUND", "بازیکن پیدا نشد");

        var played = await db.MatchParticipants.CountAsync(mp => mp.PlayerProfileId == playerProfileId
            && mp.Status == MatchParticipantStatus.Accepted && mp.Match.Status == MatchStatus.Completed, ct);

        var tagGroups = await db.MatchPlayerRatings.AsNoTracking()
            .Where(r => r.RatedPlayerProfileId == playerProfileId && r.Tags != RatingTags.None)
            .GroupBy(r => r.Tags)
            .Select(g => new { Tags = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var counts = new Dictionary<string, int>();
        foreach (var tag in Enum.GetValues<RatingTags>().Where(t => t != RatingTags.None))
        {
            var n = tagGroups.Where(g => g.Tags.HasFlag(tag)).Sum(g => g.Count);
            if (n > 0) counts[tag.ToString()] = n;
        }

        return ServiceResult<PlayerCardDto>.Success(new PlayerCardDto(p.Id, p.Name,
            CardQueryService.Avatar(p.AvatarUrl, p.AvatarUpdatedAt, p.ProfileImage), p.SkillLevel, p.RatingAverage, p.RatingCount, played, counts));
    }
}
