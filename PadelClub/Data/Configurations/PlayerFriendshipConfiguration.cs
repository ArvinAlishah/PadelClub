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

public class PlayerFriendshipConfiguration : IEntityTypeConfiguration<PlayerFriendship>
{
    public void Configure(EntityTypeBuilder<PlayerFriendship> builder)
    {
        builder.ToTable("PlayerFriendships");

        builder.HasOne(x => x.Player1).WithMany(p => p.FriendshipsAsPlayer1).HasForeignKey(x => x.Player1ProfileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Player2).WithMany(p => p.FriendshipsAsPlayer2).HasForeignKey(x => x.Player2ProfileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.RequestedByPlayerProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.Player1ProfileId, x.Player2ProfileId }).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_PlayerFriendships_Order", "[Player1ProfileId] < [Player2ProfileId]"));
    }
}
