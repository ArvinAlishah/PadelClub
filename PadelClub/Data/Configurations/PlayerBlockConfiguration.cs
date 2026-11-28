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

public class PlayerBlockConfiguration : IEntityTypeConfiguration<PlayerBlock>
{
    public void Configure(EntityTypeBuilder<PlayerBlock> builder)
    {
        builder.ToTable("PlayerBlocks");

        builder.HasOne(x => x.Blocker).WithMany(p => p.BlocksInitiated).HasForeignKey(x => x.BlockerProfileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Blocked).WithMany(p => p.BlocksReceived).HasForeignKey(x => x.BlockedProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.BlockerProfileId, x.BlockedProfileId }).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_PlayerBlocks_NotSelf", "[BlockerProfileId] <> [BlockedProfileId]"));
    }
}
