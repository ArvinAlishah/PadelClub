using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Entities.Address;
using PadelClub.Entities.Identity;
using PadelClub.Entities.Math;
using PadelClub.Enums;
using PadelPlatform.Domain.Entities;
using PadelPlatform.Domain.Entities.Identity;
using PadelPlatform.Domain.Enums;

namespace PadelClub.Data.Configurations;

public class MatchPaymentConfiguration : IEntityTypeConfiguration<MatchPayment>
{
    public void Configure(EntityTypeBuilder<MatchPayment> builder)
    {
        builder.ToTable("MatchPayments");

        builder.Property(x => x.Gateway).HasMaxLength(50);
        builder.Property(x => x.Authority).HasMaxLength(100);
        builder.Property(x => x.TrackingCode).HasMaxLength(100);

        builder.HasOne(x => x.MatchParticipant).WithMany(p => p.Payments).HasForeignKey(x => x.MatchParticipantId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.Authority);
    }
}
