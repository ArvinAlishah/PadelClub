using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class PayoutItemConfiguration : IEntityTypeConfiguration<PayoutItem>
{
    public void Configure(EntityTypeBuilder<PayoutItem> builder)
    {
        builder.ToTable("PayoutItems");

        builder.HasOne(x => x.Payout).WithMany(p => p.Items).HasForeignKey(x => x.PayoutId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.CourtBooking).WithMany().HasForeignKey(x => x.CourtBookingId).OnDelete(DeleteBehavior.Restrict);

        // هر رزرو فقط یک بار تسویه می‌شود
        builder.HasIndex(x => x.CourtBookingId).IsUnique();
    }
}
