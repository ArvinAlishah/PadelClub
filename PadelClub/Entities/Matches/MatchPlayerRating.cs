namespace PadelClub.Entities;

// امتیاز یک بازیکن به هم‌بازی خود پس از مچ. هر جفت (امتیازدهنده، امتیازگیرنده) در هر مچ فقط یک ردیف دارد
public class MatchPlayerRating : BaseEntity
{
    public int MatchId { get; set; }
    public Match Match { get; set; } = null!;

    public int RaterPlayerProfileId { get; set; }
    public PlayerProfile RaterPlayerProfile { get; set; } = null!;

    public int RatedPlayerProfileId { get; set; }
    public PlayerProfile RatedPlayerProfile { get; set; } = null!;

    // ۱ تا ۵
    public int Score { get; set; }
    public RatingTags Tags { get; set; }
    public string? Comment { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
