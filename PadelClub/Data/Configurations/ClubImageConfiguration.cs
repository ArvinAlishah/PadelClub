using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class ClubImageConfiguration : IEntityTypeConfiguration<ClubImage>
{
    public void Configure(EntityTypeBuilder<ClubImage> builder)
    {
        builder.ToTable("ClubImages");

        builder.Property(x => x.ImageUrl).HasMaxLength(1000);

        builder.HasOne(x => x.Club).WithMany(p => p.Images).HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Cascade);
    }
}
