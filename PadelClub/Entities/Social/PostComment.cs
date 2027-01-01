namespace PadelClub.Entities;

public class PostComment : BaseEntity
{
    public int PostId { get; set; }
    public Post Post { get; set; } = null!;

    public int AuthorProfileId { get; set; }
    public PlayerProfile Author { get; set; } = null!;

    public string Content { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
