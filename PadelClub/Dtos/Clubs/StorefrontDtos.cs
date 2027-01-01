namespace PadelClub.Dtos;

public record ClubHeaderDto(int Id, string Name, string? Description, int EstablishmentYear, int CityId, string CityName,
    string? Address, string? PhoneNumber, double? Latitude, double? Longitude, double AverageRating, int RatingCount,
    string? OwnerBusinessName, ClubStatus Status, List<ClubImageDto> Images, List<string> Tags,
    string? CoverImageUrl = null, string? LogoUrl = null, string? ManagerDisplayName = null,
    List<string>? Amenities = null, string? WorkingHours = null, int? CourtsCount = null,
    bool IsNew = false, string? MapUrl = null);

// صفحه غرفه باشگاه: اطلاعات، زمین‌ها (آگهی‌ها)، تورنمنت‌ها، بازی‌های باز، نظرات و محصولات بازارچه
public record ClubStorefrontDto(ClubHeaderDto Club, List<CourtCardDto> Courts, List<TournamentCardDto> Tournaments,
    List<OpenMatchCardDto> OpenMatches, List<ReviewDto> Reviews, List<ProductDto>? Products = null);
