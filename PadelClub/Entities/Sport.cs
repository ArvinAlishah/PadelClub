namespace PadelClub.Entities;

public class Sport : BaseEntity
{
    public string Name { get; set; } = null!;
    public string Slug { get; set; } = null!;
    public string? IconUrl { get; set; }
    public int DisplayOrder { get; set; }

    public List<Court> Courts { get; set; } = new();
}
