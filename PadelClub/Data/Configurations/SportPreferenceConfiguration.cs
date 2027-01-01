using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PadelClub.Data.Configurations;

public class SportPreferenceConfiguration : IEntityTypeConfiguration<PlayerSportPreference>
{
    public void Configure(EntityTypeBuilder<PlayerSportPreference> b)
    {
        b.HasIndex(x => new { x.PlayerProfileId, x.SportId }).IsUnique();
        b.Property(x => x.AttributesJson).HasMaxLength(2000);
        b.HasOne(x => x.PlayerProfile).WithMany().HasForeignKey(x => x.PlayerProfileId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Sport).WithMany().HasForeignKey(x => x.SportId).OnDelete(DeleteBehavior.Restrict);
    }
}

