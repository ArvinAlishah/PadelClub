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

public class CourtImageConfiguration : IEntityTypeConfiguration<CourtImage>
{
    public void Configure(EntityTypeBuilder<CourtImage> builder)
    {
        builder.ToTable("CourtImages");

        builder.Property(x => x.ImageUrl).HasMaxLength(1000);

        builder.HasOne(x => x.Court).WithMany(p => p.Images).HasForeignKey(x => x.CourtId).OnDelete(DeleteBehavior.Cascade);
    }
}
