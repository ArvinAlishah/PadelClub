using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;
using PadelClub.Enums;
using System.Text.RegularExpressions;

namespace PadelClub.Entities
{
    public class MatchParticipant : BaseEntity
    {
        public int MatchId { get; set; }
        public PadelClub.Entities.Macth.Match Match { get; set; } = null!;
        public int PlayerProfileId { get; set; }
        public PlayerProfile PlayerProfile { get; set; } = null!;

        // وضعیت عضویت
        public MatchParticipantStatus Status { get; set; }

        // منبع ورود
        public MatchJoinSource JoinSource { get; set; }

        // سهم نهایی بازیکن
        public decimal? ShareAmount { get; set; }

        // زمان درخواست
        public DateTime JoinedAt { get; set; }

        // زمان تأیید
        public DateTime? AcceptedAt { get; set; }

        // زمان خروج
        public DateTime? LeftAt { get; set; }

        // دلیل رد یا حذف
        public string? RejectionReason { get; set; }

        // پرداخت‌ها
        public List<MatchPayment> Payments { get; set; } = new();
    }
}