using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class CourtReviewConfiguration : IEntityTypeConfiguration<CourtReview>
{
    public void Configure(EntityTypeBuilder<CourtReview> builder)
    {
        builder.ToTable("CourtReviews");

        builder.Property(x => x.Comment).HasMaxLength(2000);
        builder.Property(x => x.AuthorName).HasMaxLength(120).IsRequired();
        builder.Property(x => x.RequesterHash).HasMaxLength(64);
        builder.Property(x => x.Status).HasConversion<int>();
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.HasOne(x => x.Court).WithMany(p => p.Reviews).HasForeignKey(x => x.CourtId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.PlayerProfile).WithMany().HasForeignKey(x => x.PlayerProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.CourtId, x.Status, x.CreatedAt });
        builder.HasIndex(x => new { x.RequesterHash, x.CourtId });
        builder.ToTable(t => t.HasCheckConstraint("CK_CourtReviews_Rating", "[Rating] BETWEEN 1 AND 5"));
    }
}
