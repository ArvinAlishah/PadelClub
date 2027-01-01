using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    public void Configure(EntityTypeBuilder<PaymentTransaction> b)
    {
        b.ToTable("PaymentTransactions");
        b.Property(x => x.Gateway).HasMaxLength(50).IsRequired();
        b.Property(x => x.Authority).HasMaxLength(200);
        b.Property(x => x.TrackingCode).HasMaxLength(100);
        b.Property(x => x.Error).HasMaxLength(500);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => new { x.Kind, x.ReferenceId, x.Status });

        b.HasMany(x => x.Attempts).WithOne(x => x.PaymentTransaction)
            .HasForeignKey(x => x.PaymentTransactionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
