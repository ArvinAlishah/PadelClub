namespace PadelClub.Entities;

// اسلاید بنر صفحه اصلی؛ ترتیب نمایش با DisplayOrder و بازه نمایش اختیاری است
public class HomeSlide : BaseEntity
{
    public string Title { get; set; } = null!;
    public string? Subtitle { get; set; }
    public string ImageUrl { get; set; } = null!;
    public string? LinkUrl { get; set; }
    public string? ButtonText { get; set; }
    public int DisplayOrder { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
