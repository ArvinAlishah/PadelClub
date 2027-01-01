using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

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
