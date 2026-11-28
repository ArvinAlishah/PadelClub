using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;
using PadelClub.Enums;
using PadelPlatform.Domain.Enums;
using PadelClub.Entities.Address;

namespace PadelClub.Entities.Macth
{
    public class Match : BaseEntity
    {
        // سازنده مچ
        public int CreatorPlayerProfileId { get; set; }
        public PlayerProfile CreatorPlayerProfile { get; set; } = null!;

        // مشخصات
        public string Title { get; set; } = null!;
        public string? Description { get; set; }

        // ظرفیت
        // تعداد بازیکنی که سازنده هنوز لازم دارد (برای نمایش در لیست بازی‌های باز)
        public int RequiredPlayersCount { get; set; }

        public int MinPlayers { get; set; } = 2;
        public int MaxPlayers { get; set; } = 4;

        // عمومی یا خصوصی
        public MatchVisibility Visibility { get; set; }

        // نحوه عضویت
        public MatchJoinMode JoinMode { get; set; }

        // قوانین ظرفیت تکمیل‌نشده
        public MatchUnfilledPolicy UnfilledPolicy { get; set; }

        // نوع تقسیم هزینه
        public MatchCostSplitType CostSplitType { get; set; }

        // هزینه کل
        public decimal TotalCost { get; set; }

        // مهلت ثبت‌نام
        public DateTime? RegistrationDeadline { get; set; }

        // مهلت پرداخت
        public DateTime? PaymentDeadline { get; set; }

        // محل بازی - برای فیلتر جستجو (مچ بدون زمین رزروشده)
        public int? CityId { get; set; }
        public City? City { get; set; }

        public int? ClubId { get; set; }
        public Club? Club { get; set; }

        // بازه زمانی پیشنهادی برای مچ بدون زمین
        public DateTime? PreferredStartAt { get; set; }
        public DateTime? PreferredEndAt { get; set; }

        // وضعیت
        public MatchStatus Status { get; set; }

        // قوانین
        public MatchRule? Rule { get; set; }

        // رزرو زمین
        public CourtBooking? CourtBooking { get; set; }

        // بازیکنان
        public List<MatchParticipant> Participants { get; set; } = new();

        // لینک‌های دعوت
        public List<MatchInvite> Invites { get; set; } = new();



    }
}