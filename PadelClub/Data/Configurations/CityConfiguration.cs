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

public class CityConfiguration : IEntityTypeConfiguration<City>
{
    public void Configure(EntityTypeBuilder<City> builder)
    {
        builder.ToTable("Cities");

        builder.Property(x => x.Name).HasMaxLength(200);

        builder.HasOne(x => x.Province).WithMany(p => p.Cities).HasForeignKey(x => x.ProvinceId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.ProvinceId, x.Name }).IsUnique();
    }
}
