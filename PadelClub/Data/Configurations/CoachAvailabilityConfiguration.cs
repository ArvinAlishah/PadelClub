using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class CoachAvailabilityConfiguration : IEntityTypeConfiguration<CoachAvailability>
{
    public void Configure(EntityTypeBuilder<CoachAvailability> builder)
    {
        builder.ToTable("CoachAvailabilities");

        builder.HasOne(x => x.Coach).WithMany().HasForeignKey(x => x.CoachId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.ReservedByPlayerProfileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CourtBooking>().WithMany().HasForeignKey(x => x.CourtBookingId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.CoachId, x.StartAt });
    }
}
