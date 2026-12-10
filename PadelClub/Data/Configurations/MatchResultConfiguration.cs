using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class MatchResultConfiguration : IEntityTypeConfiguration<MatchResult>
{
    public void Configure(EntityTypeBuilder<MatchResult> builder)
    {
        builder.ToTable("MatchResults");
        builder.HasOne(x => x.Match).WithMany().HasForeignKey(x => x.MatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.RecordedByPlayerProfile).WithMany().HasForeignKey(x => x.RecordedByPlayerProfileId).OnDelete(DeleteBehavior.Restrict);
        // هر مچ حداکثر یک نتیجه دارد
        builder.HasIndex(x => x.MatchId).IsUnique();
    }
}

public class MatchResultSetConfiguration : IEntityTypeConfiguration<MatchResultSet>
{
    public void Configure(EntityTypeBuilder<MatchResultSet> builder)
    {
        builder.ToTable("MatchResultSets");
        builder.HasOne(x => x.MatchResult).WithMany(r => r.Sets).HasForeignKey(x => x.MatchResultId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.MatchResultId, x.SetNumber }).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_MatchResultSets_Games", "[TeamAGames] BETWEEN 0 AND 20 AND [TeamBGames] BETWEEN 0 AND 20"));
    }
}

public class MatchResultPlayerConfiguration : IEntityTypeConfiguration<MatchResultPlayer>
{
    public void Configure(EntityTypeBuilder<MatchResultPlayer> builder)
    {
        builder.ToTable("MatchResultPlayers");
        builder.HasOne(x => x.MatchResult).WithMany(r => r.Players).HasForeignKey(x => x.MatchResultId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.PlayerProfile).WithMany().HasForeignKey(x => x.PlayerProfileId).OnDelete(DeleteBehavior.Restrict);
        // یک بازیکن در یک نتیجه فقط یک بار می‌آید
        builder.HasIndex(x => new { x.MatchResultId, x.PlayerProfileId }).IsUnique();
        // آمار بازیکن بر اساس همین ایندکس خوانده می‌شود
        builder.HasIndex(x => x.PlayerProfileId);
    }
}
