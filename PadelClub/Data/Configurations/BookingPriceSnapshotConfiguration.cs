using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Entities.Address;
using PadelClub.Entities.Identity;
using PadelClub.Entities.Macth;
using PadelClub.Enums;
using PadelPlatform.Domain.Entities;
using PadelPlatform.Domain.Entities.Identity;
using PadelPlatform.Domain.Enums;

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
