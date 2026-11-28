using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// پیام داخلی
public class ChatMessage : BaseEntity
{
    public int ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;

    public int SenderUserId { get; set; }

    public string Body { get; set; } = null!;

    public DateTime SentAt { get; set; }
}
