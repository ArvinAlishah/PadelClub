using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Dtos;

namespace PadelClub.Services;

public sealed record CourtRuleError(int Status, string Code, string Message);

// قواعد مشترک ثبت/ویرایش زمین برای پنل مالک و پنل ادمین
public static class CourtValidation
{
    public const int MaxImages = 14;
    public const int MaxFeatures = 20;

    public static readonly Expression<Func<Court, CourtDto>> ToDto = c =>
        new CourtDto(c.Id, c.ClubId, c.Name, c.Description, c.HourlyRate, c.MinimumBookingPayment, c.Features,
            c.AverageRating, c.RatingCount,
            c.Images.OrderBy(i => i.DisplayOrder).Select(i => new ClubImageDto(i.ImageUrl, i.IsMain, i.DisplayOrder)).ToList(),
            c.SportId, c.Sport.Name, c.IsIndoor, c.SurfaceType, c.HasLighting, c.RulesNotes);

    public static async Task<CourtRuleError?> ValidateAsync(AppDbContext db, int clubId, CourtUpsertDto dto,
        int? excludeCourtId, CancellationToken ct)
    {
        if (dto.MinimumBookingPayment > dto.HourlyRate)
            return new(400, "INVALID_MIN_PAYMENT", "حداقل پیش‌پرداخت نمی‌تواند از قیمت ساعتی بیشتر باشد");
        if (dto.ImageUrls is { Count: > MaxImages })
            return new(400, "TOO_MANY_IMAGES", $"حداکثر {MaxImages} عکس مجاز است");
        if (dto.Features is { Count: > MaxFeatures })
            return new(400, "TOO_MANY_FEATURES", $"حداکثر {MaxFeatures} ویژگی مجاز است");

        var name = dto.Name.Trim();
        if (name.Length == 0)
            return new(400, "VALIDATION_ERROR", "نام زمین الزامی است");

        if (!await db.Sports.AnyAsync(s => s.Id == dto.SportId && s.IsActive, ct))
            return new(400, "INVALID_SPORT", "ورزش انتخاب‌شده معتبر نیست");

        var duplicate = await db.Courts.AnyAsync(c => c.ClubId == clubId && c.IsActive
            && (excludeCourtId == null || c.Id != excludeCourtId)
            && c.Name.ToLower() == name.ToLower(), ct);
        if (duplicate)
            return new(409, "DUPLICATE_COURT_NAME", "زمینی با این نام در این باشگاه وجود دارد");

        return null;
    }

    public static void Apply(Court court, CourtUpsertDto dto)
    {
        court.Name = dto.Name.Trim();
        court.Description = dto.Description;
        court.SportId = dto.SportId;
        court.IsIndoor = dto.IsIndoor;
        court.SurfaceType = string.IsNullOrWhiteSpace(dto.SurfaceType) ? null : dto.SurfaceType.Trim();
        court.HasLighting = dto.HasLighting;
        court.RulesNotes = string.IsNullOrWhiteSpace(dto.RulesNotes) ? null : dto.RulesNotes.Trim();
        court.HourlyRate = dto.HourlyRate;
        court.MinimumBookingPayment = dto.MinimumBookingPayment;
        court.Features = dto.Features?.Select(f => f.Trim()).Where(f => f.Length > 0).Distinct().ToList() ?? new List<string>();

        if (dto.ImageUrls is not null)
        {
            court.Images.Clear();
            for (var i = 0; i < dto.ImageUrls.Count; i++)
                court.Images.Add(new CourtImage { ImageUrl = dto.ImageUrls[i], IsMain = i == 0, DisplayOrder = i });
        }
    }
}
