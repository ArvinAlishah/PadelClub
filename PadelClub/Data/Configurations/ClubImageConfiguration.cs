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

public class ClubImageConfiguration : IEntityTypeConfiguration<ClubImage>
{
    public void Configure(EntityTypeBuilder<ClubImage> builder)
    {
        builder.ToTable("ClubImages");

        builder.Property(x => x.ImageUrl).HasMaxLength(1000);

        builder.HasOne(x => x.Club).WithMany(p => p.Images).HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Cascade);
    }
}
