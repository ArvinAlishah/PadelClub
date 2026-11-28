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

public class CoachConfiguration : IEntityTypeConfiguration<Coach>
{
    public void Configure(EntityTypeBuilder<Coach> builder)
    {
        builder.ToTable("Coaches");

        builder.Property(x => x.Specialization).HasMaxLength(200);
        builder.Property(x => x.Biography).HasMaxLength(2000);

        builder.HasOne(x => x.User).WithOne().HasForeignKey<Coach>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
