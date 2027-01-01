using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class PlayerProfileConfiguration : IEntityTypeConfiguration<PlayerProfile>
{
    public void Configure(EntityTypeBuilder<PlayerProfile> builder)
    {
        builder.Property(x => x.Username).HasMaxLength(30);
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.AvatarUrl).HasMaxLength(1000);

        builder.HasIndex(x => x.Username)
            .IsUnique()
            .HasFilter("[Username] IS NOT NULL");
    }
}
