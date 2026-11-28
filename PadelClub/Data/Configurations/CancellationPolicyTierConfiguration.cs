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

public class CancellationPolicyTierConfiguration : IEntityTypeConfiguration<CancellationPolicyTier>
{
    public void Configure(EntityTypeBuilder<CancellationPolicyTier> builder)
    {
        builder.ToTable("CancellationPolicyTiers");

        builder.Property(x => x.RefundPercent).HasPrecision(5, 2);

        builder.HasOne(x => x.CancellationPolicy).WithMany(p => p.Tiers).HasForeignKey(x => x.CancellationPolicyId).OnDelete(DeleteBehavior.Cascade);

        builder.ToTable(t => t.HasCheckConstraint("CK_CancellationPolicyTiers_Percent", "[RefundPercent] BETWEEN 0 AND 100"));
    }
}
