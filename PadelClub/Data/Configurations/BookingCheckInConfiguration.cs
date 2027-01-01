using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class BookingCheckInConfiguration : IEntityTypeConfiguration<BookingCheckIn>
{
    public void Configure(EntityTypeBuilder<BookingCheckIn> builder)
    {
        builder.ToTable("BookingCheckIns");

        builder.HasOne(x => x.CourtBooking).WithMany().HasForeignKey(x => x.CourtBookingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CheckedInByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
