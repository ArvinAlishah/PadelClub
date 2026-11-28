using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// گفتگو بین کاربران (آگهی، مربی، مستقیم)
public class Conversation : BaseEntity
{
    public ConversationType Type { get; set; }

    public int? ListingId { get; set; }
    public int? CoachId { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? LastMessageAt { get; set; }

    public List<ConversationParticipant> Participants { get; set; } = new();
    public List<ChatMessage> Messages { get; set; } = new();
}
