using PadelPlatform.Domain.Common;
using PadelClub.Enums;
using PadelClub.Entities.Macth;

namespace PadelClub.Entities
{
    public class MatchInvite : BaseEntity
    {
        public int MatchId { get; set; }
        public Match Match { get; set; } = null!;

        // هش توکن لینک
        public string TokenHash { get; set; } = null!;

        // سازنده لینک
        public int CreatedByPlayerProfileId { get; set; }

        // دعوت مستقیم یک دوست مشخص (خالی = لینک عمومی)
        public int? InvitedPlayerProfileId { get; set; }
        public PlayerProfile? InvitedPlayerProfile { get; set; }

        // وضعیت لینک
        public MatchInviteStatus Status { get; set; }

        // تاریخ انقضا
        public DateTime? ExpiresAt { get; set; }

        // حداکثر تعداد استفاده
        public int? MaxUses { get; set; }

        // تعداد استفاده
        public int UsedCount { get; set; }

        // زمان ایجاد
        public DateTime CreatedAt { get; set; }

        public DateTime? RevokedAt { get; set; }
    }
}