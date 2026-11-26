using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities
{
    public class RentalOwnerProfile : BaseEntity
    {
        public int UserId { get; set; }

        public User User { get; set; } = null!;

        public string? BusinessName { get; set; }

        public string? Description { get; set; }

        public string? ContactNumber { get; set; }

        public bool IsVerified { get; set; }

        public Club? Club { get; set; }
    }
}