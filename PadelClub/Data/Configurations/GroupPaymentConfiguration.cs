using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class GroupPaymentConfiguration : IEntityTypeConfiguration<GroupPayment>
{
    public void Configure(EntityTypeBuilder<GroupPayment> b)
    {
        b.ToTable("GroupPayments");
        b.Property(x => x.TotalAmount).HasPrecision(18, 2);
        b.Property(x => x.InvitationToken).HasMaxLength(128).IsRequired();
        b.HasIndex(x => x.InvitationToken).IsUnique();

        b.HasOne(x => x.Order).WithMany()
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.Creator).WithMany()
            .HasForeignKey(x => x.CreatorUserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasMany(x => x.Participants).WithOne(x => x.GroupPayment)
            .HasForeignKey(x => x.GroupPaymentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class GroupPaymentParticipantConfiguration : IEntityTypeConfiguration<GroupPaymentParticipant>
{
    public void Configure(EntityTypeBuilder<GroupPaymentParticipant> b)
    {
        b.ToTable("GroupPaymentParticipants");
        b.Property(x => x.ShareAmount).HasPrecision(18, 2);
        b.Property(x => x.Gateway).HasMaxLength(50);
        b.Property(x => x.Authority).HasMaxLength(200);
        b.Property(x => x.TrackingCode).HasMaxLength(100);
        b.HasIndex(x => new { x.GroupPaymentId, x.UserId }).IsUnique();
        b.Property(x => x.Status).HasConversion<int>();

        b.HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
