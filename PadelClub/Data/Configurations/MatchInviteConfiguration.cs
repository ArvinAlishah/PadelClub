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

public class MatchInviteConfiguration : IEntityTypeConfiguration<MatchInvite>
{
    public void Configure(EntityTypeBuilder<MatchInvite> builder)
    {
        builder.ToTable("MatchInvites");

        builder.Property(x => x.TokenHash).HasMaxLength(128);

        builder.HasOne(x => x.Match).WithMany(p => p.Invites).HasForeignKey(x => x.MatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.InvitedPlayerProfile).WithMany().HasForeignKey(x => x.InvitedPlayerProfileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.CreatedByPlayerProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.TokenHash).IsUnique();
    }
}
