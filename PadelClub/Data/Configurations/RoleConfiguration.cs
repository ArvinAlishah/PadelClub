using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("Roles");

        builder.Property(x => x.DisplayName).HasMaxLength(100);

        builder.HasIndex(x => x.DisplayName).IsUnique();
        builder.HasData(
            new Role { Id = 1, DisplayName = "Player", IsActive = true },
            new Role { Id = 2, DisplayName = "Coach", IsActive = true },
            new Role { Id = 3, DisplayName = "ClubOwner", IsActive = true },
            new Role { Id = 4, DisplayName = "Staff", IsActive = true },
            new Role { Id = 5, DisplayName = "Admin", IsActive = true },
            new Role { Id = 6, DisplayName = "SuperAdmin", IsActive = true });
    }
}
