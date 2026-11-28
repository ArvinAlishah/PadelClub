using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Entities.Address;
using PadelClub.Entities.Identity;
using PadelClub.Entities.Math;
using PadelClub.Enums;
using PadelPlatform.Domain.Entities;
using PadelPlatform.Domain.Entities.Identity;
using PadelPlatform.Domain.Enums;

namespace PadelClub.Data.Configurations;

public class CourtBookingConfiguration : IEntityTypeConfiguration<CourtBooking>
{
    public void Configure(EntityTypeBuilder<CourtBooking> builder)
    {
        builder.ToTable("CourtBookings");

        builder.HasOne(x => x.CourtTimeSlot).WithMany().HasForeignKey(x => x.CourtTimeSlotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Match).WithOne(p => p.CourtBooking).HasForeignKey<CourtBooking>(x => x.MatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.BookerPlayerProfile).WithMany().HasForeignKey(x => x.BookerPlayerProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.BookerPlayerProfileId, x.Status });
        // برای جاب expire_holds
        builder.HasIndex(x => new { x.Status, x.HoldExpiresAt });
    }
}
