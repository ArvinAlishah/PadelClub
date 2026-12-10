using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class CoachReviewConfiguration : IEntityTypeConfiguration<CoachReview>
{
    public void Configure(EntityTypeBuilder<CoachReview> builder)
    {
        builder.ToTable("CoachReviews");

        builder.Property(x => x.Comment).HasMaxLength(2000);

        builder.HasOne(x => x.Coach).WithMany(p => p.CoachReview).HasForeignKey(x => x.CoachId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.PlayerProfile).WithMany().HasForeignKey(x => x.PlayerProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.CoachId, x.PlayerProfileId }).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_CoachReviews_Rating", "[Rating] BETWEEN 1 AND 5"));
    }
}
