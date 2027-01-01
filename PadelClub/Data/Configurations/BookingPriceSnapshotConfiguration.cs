using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class BookingPriceSnapshotConfiguration : IEntityTypeConfiguration<BookingPriceSnapshot>
{
    public void Configure(EntityTypeBuilder<BookingPriceSnapshot> builder)
    {
        builder.ToTable("BookingPriceSnapshots");

        builder.Property(x => x.CommissionPercent).HasPrecision(5, 2);

        builder.HasOne(x => x.CourtBooking).WithOne().HasForeignKey<BookingPriceSnapshot>(x => x.CourtBookingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Coupon>().WithMany().HasForeignKey(x => x.CouponId).OnDelete(DeleteBehavior.Restrict);
    }
}
