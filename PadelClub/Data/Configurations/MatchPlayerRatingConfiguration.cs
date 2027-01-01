using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class MatchPlayerRatingConfiguration : IEntityTypeConfiguration<MatchPlayerRating>
{
    public void Configure(EntityTypeBuilder<MatchPlayerRating> builder)
    {
        builder.ToTable("MatchPlayerRatings");

        builder.Property(x => x.Comment).HasMaxLength(2000);

        builder.HasOne(x => x.Match).WithMany().HasForeignKey(x => x.MatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.RaterPlayerProfile).WithMany().HasForeignKey(x => x.RaterPlayerProfileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.RatedPlayerProfile).WithMany().HasForeignKey(x => x.RatedPlayerProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.MatchId, x.RaterPlayerProfileId, x.RatedPlayerProfileId }).IsUnique();
        builder.HasIndex(x => x.RatedPlayerProfileId);
        builder.ToTable(t => t.HasCheckConstraint("CK_MatchPlayerRatings_Score", "[Score] BETWEEN 1 AND 5 AND [RaterPlayerProfileId] <> [RatedPlayerProfileId]"));
    }
}
