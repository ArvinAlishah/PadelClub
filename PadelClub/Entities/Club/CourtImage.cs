using PadelPlatform.Domain.Common;

namespace PadelPlatform.Domain.Entities;

public class CourtImage : BaseEntity
{
    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;

    public string ImageUrl { get; set; } = null!;

    public bool IsMain { get; set; }

    public int DisplayOrder { get; set; }
}