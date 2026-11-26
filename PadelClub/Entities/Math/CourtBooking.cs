using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities
{
    public class CourtBooking : BaseEntity
    {
        public int CourtTimeSlotId { get; set; }
        public CourtTimeSlot CourtTimeSlot { get; set; } = null!;

        // ممکن است رزرو به مچ متصل نباشد
        public int? MatchId { get; set; }
        public Match? Match { get; set; }

        public int BookerPlayerProfileId { get; set; }
        public PlayerProfile BookerPlayerProfile { get; set; } = null!;

        public decimal TotalPrice { get; set; }

        public CourtBookingStatus Status { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime? ConfirmedAt { get; set; }
    }
}