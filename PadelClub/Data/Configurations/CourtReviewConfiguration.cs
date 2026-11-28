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

public class CourtReviewConfiguration : IEntityTypeConfiguration<CourtReview>
{
    public void Configure(EntityTypeBuilder<CourtReview> builder)
    {
        builder.ToTable("CourtReviews");

        builder.Property(x => x.Comment).HasMaxLength(2000);

        builder.HasOne(x => x.Court).WithMany(p => p.Reviews).HasForeignKey(x => x.CourtId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.PlayerProfile).WithMany().HasForeignKey(x => x.PlayerProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.ToTable(t => t.HasCheckConstraint("CK_CourtReviews_Rating", "[Rating] BETWEEN 1 AND 5"));
    }
}
