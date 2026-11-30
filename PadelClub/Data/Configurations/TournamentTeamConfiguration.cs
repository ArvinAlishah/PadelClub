using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class TournamentTeamConfiguration : IEntityTypeConfiguration<TournamentTeam>
{
    public void Configure(EntityTypeBuilder<TournamentTeam> builder)
    {
        builder.ToTable("TournamentTeams");

        builder.Property(x => x.TeamName).HasMaxLength(100);

        builder.HasOne(x => x.Tournament).WithMany(p => p.Teams).HasForeignKey(x => x.TournamentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Player1).WithMany().HasForeignKey(x => x.Player1ProfileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Player2).WithMany().HasForeignKey(x => x.Player2ProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TournamentId, x.Status });
    }
}
