namespace PadelPlatform.Domain.Common;

public abstract class BaseEntity
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }

    public int? CretedbyId { set; get; }

    public int? UpdateBy { set; get; }
    public bool IsActive { set; get; }
}
