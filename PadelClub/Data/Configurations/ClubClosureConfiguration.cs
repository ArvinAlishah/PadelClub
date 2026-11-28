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

public class ClubClosureConfiguration : IEntityTypeConfiguration<ClubClosure>
{
    public void Configure(EntityTypeBuilder<ClubClosure> builder)
    {
        builder.ToTable("ClubClosures");

        builder.Property(x => x.Reason).HasMaxLength(1000);

        builder.HasOne(x => x.Club).WithMany().HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Court).WithMany().HasForeignKey(x => x.CourtId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.ClubId, x.StartDate, x.EndDate });
    }
}
