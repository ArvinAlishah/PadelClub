using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class ClubSettingsConfiguration : IEntityTypeConfiguration<ClubSettings>
{
    public void Configure(EntityTypeBuilder<ClubSettings> builder)
    {
        builder.ToTable("ClubSettings");

        builder.Property(x => x.Timezone).HasMaxLength(64);

        builder.HasOne(x => x.Club).WithOne().HasForeignKey<ClubSettings>(x => x.ClubId).OnDelete(DeleteBehavior.Restrict);
    }
}
