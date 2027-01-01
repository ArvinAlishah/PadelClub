using PadelClub.Enums;

namespace PadelClub.Entities;

public class Post : BaseEntity
{
    public int AuthorProfileId { get; set; }
    public PlayerProfile Author { get; set; } = null!;

    public string Caption { get; set; } = string.Empty;

    public string? MediaUrl { get; set; }

    public PostMediaType MediaType { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
