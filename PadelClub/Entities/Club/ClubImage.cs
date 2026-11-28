using PadelPlatform.Domain.Common;

namespace PadelPlatform.Domain.Entities;

public class ClubImage : BaseEntity
{
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;

    public string ImageUrl { get; set; } = null!;

    public bool IsMain { get; set; }

    public int DisplayOrder { get; set; }
}