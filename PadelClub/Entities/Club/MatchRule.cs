using PadelClub.Entities.Macth;
 
using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using System.Reflection;

namespace PadelClub.Entities
{
    public class MatchRule : BaseEntity
    {
        public int MatchId { get; set; }
        public Match Match { get; set; } = null!;

        // محدودیت سنی
        public int? MinAge { get; set; }
        public int? MaxAge { get; set; }

        // جنسیت مجاز
        public GenderEnum? RequiredGender { get; set; }

        // سطح مهارت
        public PlayerSkillLevel? MinSkillLevel { get; set; }
        public PlayerSkillLevel? MaxSkillLevel { get; set; }

        public string? Description { get; set; }
    }
}