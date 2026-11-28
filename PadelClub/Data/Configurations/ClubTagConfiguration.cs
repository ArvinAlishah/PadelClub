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

public class ClubTagConfiguration : IEntityTypeConfiguration<ClubTag>
{
    public void Configure(EntityTypeBuilder<ClubTag> builder)
    {
        builder.ToTable("ClubTags");

        builder.Property(x => x.Name).HasMaxLength(200);

        builder.HasOne(x => x.Club).WithMany().HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.ClubId, x.Name }).IsUnique();
        builder.HasIndex(x => x.Name);
    }
}
