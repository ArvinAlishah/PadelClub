using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class PriceModifierConfiguration : IEntityTypeConfiguration<PriceModifier>
{
    public void Configure(EntityTypeBuilder<PriceModifier> builder)
    {
        builder.ToTable("PriceModifiers");

        builder.Property(x => x.Percent).HasPrecision(5, 2);

        builder.HasOne(x => x.Club).WithMany().HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Court).WithMany().HasForeignKey(x => x.CourtId).OnDelete(DeleteBehavior.Restrict);
    }
}
