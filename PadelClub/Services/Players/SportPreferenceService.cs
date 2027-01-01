using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;

namespace PadelClub.Services;

public class SportPreferenceService(AppDbContext db)
{
    public static IReadOnlyList<SportAttributeDto> Attributes(string slug) => slug.ToLowerInvariant() switch
    {
        "padel" or "tennis" or "badminton" or "squash" or "table-tennis" =>
        [new("dominantHand", "Dominant hand", "enum", ["right", "left", "both"]),
         new("preferredSide", "Preferred side", "enum", ["left", "right", "any"])],
        "football" or "futsal" => [new("position", "Position", "enum", ["goalkeeper", "defender", "midfielder", "forward", "any"])],
        "basketball" => [new("position", "Position", "enum", ["guard", "forward", "center", "any"])],
        "volleyball" => [new("position", "Position", "enum", ["setter", "outside", "opposite", "middle", "libero", "any"])],
        _ => []
    };

    public async Task<List<SportSchemaDto>> SchemasAsync(CancellationToken ct)
    {
        var sports = await db.Sports.AsNoTracking().OrderBy(s => s.DisplayOrder).ThenBy(s => s.Id).ToListAsync(ct);
        return sports.Select(s => new SportSchemaDto(s.Id, s.Name, s.Slug, s.IconUrl, Attributes(s.Slug))).ToList();
    }

    public async Task<List<SportPreferenceDto>> GetAsync(int profileId, CancellationToken ct)
    {
        var rows = await db.PlayerSportPreferences.AsNoTracking().Where(p => p.PlayerProfileId == profileId)
            .Include(p => p.Sport).OrderBy(p => p.Sport.DisplayOrder).ThenBy(p => p.SportId).ToListAsync(ct);
        return rows.Select(p => new SportPreferenceDto(p.SportId, p.Sport.Name, p.Sport.Slug, p.SkillLevel,
            JsonSerializer.Deserialize<Dictionary<string, string>>(p.AttributesJson) ?? [])).ToList();
    }

    public async Task<ServiceResult<List<SportPreferenceDto>>> ReplaceAsync(int profileId, UpdateSportsDto input, CancellationToken ct)
    {
        if (input.Sports is null || input.Sports.Count > 50 || input.Sports.Select(s => s.SportId).Distinct().Count() != input.Sports.Count)
            return ServiceResult<List<SportPreferenceDto>>.Fail(400, "INVALID_SPORTS", "ورزش‌های انتخاب‌شده معتبر نیستند");
        var ids = input.Sports.Select(s => s.SportId).ToList();
        var sports = await db.Sports.Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        if (sports.Count != ids.Count)
            return ServiceResult<List<SportPreferenceDto>>.Fail(400, "INVALID_SPORT", "ورزش معتبر نیست");
        foreach (var item in input.Sports)
        {
            if (item.SkillLevel.HasValue && !Enum.IsDefined(item.SkillLevel.Value))
                return ServiceResult<List<SportPreferenceDto>>.Fail(400, "INVALID_SKILL_LEVEL", "سطح مهارت معتبر نیست");
            var schema = Attributes(sports[item.SportId].Slug);
            foreach (var (key, value) in item.Attributes ?? [])
            {
                var field = schema.FirstOrDefault(f => f.Key == key);
                if (field is null || value.ValueKind != JsonValueKind.String || !field.AllowedValues.Contains(value.GetString()!))
                    return ServiceResult<List<SportPreferenceDto>>.Fail(400, "INVALID_SPORT_ATTRIBUTE", "ویژگی ورزش معتبر نیست");
            }
        }
        var current = await db.PlayerSportPreferences.Where(p => p.PlayerProfileId == profileId).ToListAsync(ct);
        db.PlayerSportPreferences.RemoveRange(current.Where(p => !ids.Contains(p.SportId)));
        foreach (var item in input.Sports)
        {
            var row = current.FirstOrDefault(p => p.SportId == item.SportId);
            if (row is null)
            {
                row = new PlayerSportPreference { PlayerProfileId = profileId, SportId = item.SportId };
                db.PlayerSportPreferences.Add(row);
            }
            row.SkillLevel = item.SkillLevel;
            row.AttributesJson = JsonSerializer.Serialize(item.Attributes ?? []);
        }
        await db.SaveChangesAsync(ct);
        return ServiceResult<List<SportPreferenceDto>>.Success(await GetAsync(profileId, ct));
    }
}
