using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class BookingStatusHistoryConfiguration : IEntityTypeConfiguration<BookingStatusHistory>
{
    public void Configure(EntityTypeBuilder<BookingStatusHistory> builder)
    {
        builder.ToTable("BookingStatusHistories");

        builder.Property(x => x.Reason).HasMaxLength(1000);

        builder.HasOne(x => x.CourtBooking).WithMany().HasForeignKey(x => x.CourtBookingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.CourtBookingId);
    }
}
