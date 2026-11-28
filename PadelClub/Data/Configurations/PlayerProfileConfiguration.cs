using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Entities.Address;
using PadelClub.Entities.Identity;
using System.Text.Json;
using PadelClub.Enums;
using PadelPlatform.Domain.Entities;
using PadelPlatform.Domain.Entities.Identity;
using PadelPlatform.Domain.Enums;

namespace PadelClub.Data.Configurations;

public class PlayerProfileConfiguration : IEntityTypeConfiguration<PlayerProfile>
{
    public void Configure(EntityTypeBuilder<PlayerProfile> builder)
    {
        builder.ToTable("PlayerProfiles");

        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.AvatarUrl).HasMaxLength(1000);

        builder.HasOne(x => x.User).WithOne().HasForeignKey<PlayerProfile>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.ProfileImage)
    .HasConversion(
        v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
        v => JsonSerializer.Deserialize<List<string>>(
            v, (JsonSerializerOptions?)null) ?? new List<string>()
    );
    }
}
