using PadelPlatform.Domain.Common;

namespace PadelClub.Common
{
    public class PlayerTracker : BaseEntity
    {

        public int UserId { get; set; }

        public int  TotalPlayedCourt { get; set; }

        public int TotalRejectedcourt { get; set; }

        public TimeSpan? PlayDuration { get; set; }

        public int ToTalMoneySpent { set; get; }

        public int TotalAddClick { get; set; }

        public string? Metadata { get; set; }



    }
}



