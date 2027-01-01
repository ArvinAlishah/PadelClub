using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class MatchResultConfiguration : IEntityTypeConfiguration<MatchResult>
{
    public void Configure(EntityTypeBuilder<MatchResult> builder)
    {
        builder.ToTable("MatchResults");

        builder.Property(x => x.VoidReason).HasMaxLength(1000);

        builder.HasOne(x => x.Match).WithMany().HasForeignKey(x => x.MatchId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.MatchId).IsUnique();
        builder.HasIndex(x => new { x.MatchId, x.IsVoided });
    }
}

public class MatchResultPlayerConfiguration : IEntityTypeConfiguration<MatchResultPlayer>
{
    public void Configure(EntityTypeBuilder<MatchResultPlayer> builder)
    {
        builder.ToTable("MatchResultPlayers");

        builder.HasOne(x => x.MatchResult).WithMany(r => r.Players).HasForeignKey(x => x.MatchResultId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.PlayerProfile).WithMany().HasForeignKey(x => x.PlayerProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.MatchResultId, x.PlayerProfileId }).IsUnique();
    }
}

public class MatchResultSetConfiguration : IEntityTypeConfiguration<MatchResultSet>
{
    public void Configure(EntityTypeBuilder<MatchResultSet> builder)
    {
        builder.ToTable("MatchResultSets");

        builder.HasOne(x => x.MatchResult).WithMany(r => r.Sets).HasForeignKey(x => x.MatchResultId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.MatchResultId, x.SortOrder });
    }
}
