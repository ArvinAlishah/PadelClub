using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class PackagePurchaseConfiguration : IEntityTypeConfiguration<PackagePurchase>
{
    public void Configure(EntityTypeBuilder<PackagePurchase> builder)
    {
        builder.ToTable("PackagePurchases");

        builder.HasOne(x => x.ClubPackage).WithMany().HasForeignKey(x => x.ClubPackageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.PlayerProfile).WithMany().HasForeignKey(x => x.PlayerProfileId).OnDelete(DeleteBehavior.Restrict);
    }
}
