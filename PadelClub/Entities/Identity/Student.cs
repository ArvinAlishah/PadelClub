using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities
{
    public class Student : BaseEntity
    {
        public int CoachId { get; set; }
        public Coach Coach { get; set; } = null!;

        public int PlayerProfileId { get; set; }
        public PlayerProfile PlayerProfile { get; set; } = null!;

        public int TotalPracticeHours { get; set; }

        public DateTime EnrollmentDate { get; set; }

    }
}