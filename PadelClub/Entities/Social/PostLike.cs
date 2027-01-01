namespace PadelClub.Entities;

public class PostLike : BaseEntity
{
    public int PostId { get; set; }
    public Post Post { get; set; } = null!;

    public int AuthorProfileId { get; set; }

    public DateTime CreatedAt { get; set; }
}
