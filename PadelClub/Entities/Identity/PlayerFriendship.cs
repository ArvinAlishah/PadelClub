using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;
using PadelPlatform.Domain.Enums;

namespace PadelPlatform.Domain.Entities;

public class PlayerFriendship : BaseEntity
{
    // Always the smaller PlayerProfileId
    public int Player1ProfileId { get; set; }
    public PlayerProfile Player1 { get; set; } = null!;

    // Always the larger PlayerProfileId
    public int Player2ProfileId { get; set; }
    public PlayerProfile Player2 { get; set; } = null!;

    // Player who sent the request
    public int RequestedByPlayerProfileId { get; set; }

    public FriendshipStatus Status { get; set; }

    public DateTime? RespondedAt { get; set; }
}