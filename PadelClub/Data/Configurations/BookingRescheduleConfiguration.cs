using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class BookingRescheduleConfiguration : IEntityTypeConfiguration<BookingReschedule>
{
    public void Configure(EntityTypeBuilder<BookingReschedule> builder)
    {
        builder.ToTable("BookingReschedules");

        builder.HasOne(x => x.CourtBooking).WithMany().HasForeignKey(x => x.CourtBookingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CourtTimeSlot>().WithMany().HasForeignKey(x => x.OldTimeSlotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CourtTimeSlot>().WithMany().HasForeignKey(x => x.NewTimeSlotId).OnDelete(DeleteBehavior.Restrict);
    }
}
