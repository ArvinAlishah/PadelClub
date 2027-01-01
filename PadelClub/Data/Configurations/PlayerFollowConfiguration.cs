using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class PlayerFollowConfiguration : IEntityTypeConfiguration<PlayerFollow>
{
    public void Configure(EntityTypeBuilder<PlayerFollow> builder)
    {
        builder.ToTable("PlayerFollows");

        builder.HasOne(x => x.Follower).WithMany(p => p.FollowsInitiated)
            .HasForeignKey(x => x.FollowerProfileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Following).WithMany(p => p.FollowsReceived)
            .HasForeignKey(x => x.FollowingProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.FollowerProfileId, x.FollowingProfileId }).IsUnique();
        builder.HasIndex(x => new { x.FollowingProfileId, x.Status });
    }
}
