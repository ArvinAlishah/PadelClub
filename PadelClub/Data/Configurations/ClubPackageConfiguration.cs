using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class ClubPackageConfiguration : IEntityTypeConfiguration<ClubPackage>
{
    public void Configure(EntityTypeBuilder<ClubPackage> builder)
    {
        builder.ToTable("ClubPackages");

        builder.Property(x => x.Name).HasMaxLength(200);

        builder.HasOne(x => x.Club).WithMany().HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Restrict);
    }
}
