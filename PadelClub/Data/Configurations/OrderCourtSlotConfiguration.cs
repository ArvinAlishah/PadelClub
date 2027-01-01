using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class OrderCourtSlotConfiguration : IEntityTypeConfiguration<OrderCourtSlot>
{
    public void Configure(EntityTypeBuilder<OrderCourtSlot> builder)
    {
        builder.ToTable("OrderCourtSlots");

        builder.HasOne(x => x.Order).WithMany(o => o.CourtSlots).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Court).WithMany().HasForeignKey(x => x.CourtId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.CourtBooking).WithMany().HasForeignKey(x => x.CourtBookingId).OnDelete(DeleteBehavior.Restrict);
    }
}
