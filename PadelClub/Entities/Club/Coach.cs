using Microsoft.AspNetCore.Mvc.ViewEngines;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities
{
    public class Coach : BaseEntity
    {
        public int UserId { get; set; }
        public User User { get; set; } = null!;

        public int ExperienceYears { get; set; }

        public string Specialization { get; set; } = null!;

        public string? Biography { get; set; }

        public decimal HourlyRate { get; set; }

        public bool IsVerified { get; set; }

        public int TotalStudents { get; set; }

        public double AverageRating { get; set; }

        public List<Student> Students { get; set; } = new();

        public List<CoachReview> CoachReview { get; set; } = new();
    }
}