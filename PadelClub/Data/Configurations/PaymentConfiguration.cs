using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");

        builder.Property(x => x.Gateway).HasMaxLength(50);
        builder.Property(x => x.Authority).HasMaxLength(100);
        builder.Property(x => x.TrackingCode).HasMaxLength(100);

        builder.HasOne(x => x.BookingParticipant).WithMany().HasForeignKey(x => x.BookingParticipantId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.Authority);
    }
}
