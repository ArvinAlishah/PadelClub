using PadelClub.Enums;

namespace PadelClub.Entities;

public class GroupPaymentParticipant : BaseEntity
{
    public int GroupPaymentId { get; set; }
    public GroupPayment GroupPayment { get; set; } = null!;

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public decimal ShareAmount { get; set; }
    public GroupShareStatus Status { get; set; }

    public string? Gateway { get; set; }
    public string? Authority { get; set; }
    public string? TrackingCode { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
}
