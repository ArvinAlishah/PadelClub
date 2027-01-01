using PadelClub.Enums;

namespace PadelClub.Entities;

// پرداخت گروهی سفارش (دنگی)
public class GroupPayment : BaseEntity
{
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public int CreatorUserId { get; set; }
    public User Creator { get; set; } = null!;

    public GroupPaymentSplitType SplitType { get; set; }
    public decimal TotalAmount { get; set; }

    public GroupPaymentStatus Status { get; set; }

    public string InvitationToken { get; set; } = null!;
    public DateTime TokenExpiresAt { get; set; }

    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public List<GroupPaymentParticipant> Participants { get; set; } = new();
}
