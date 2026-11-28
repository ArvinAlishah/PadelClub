using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Enums;

namespace PadelClub.Entities
{
    public class MatchPayment : BaseEntity
    {
        public int MatchParticipantId { get; set; }
        public MatchParticipant MatchParticipant { get; set; } = null!;

        public decimal Amount { get; set; }

        public MatchPaymentStatus Status { get; set; }

        public string? Gateway { get; set; }
        public string? Authority { get; set; }
        public string? TrackingCode { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime? PaidAt { get; set; }
    }
}