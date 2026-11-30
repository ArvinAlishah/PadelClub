namespace PadelClub.Enums;

// برچسب‌های اختیاری هنگام امتیازدادن به هم‌بازی
[Flags]
public enum RatingTags
{
    None = 0,
    Punctual = 1,
    FairPlay = 2,
    GoodLevel = 4,
    Friendly = 8,
    GoodTeamwork = 16
}
