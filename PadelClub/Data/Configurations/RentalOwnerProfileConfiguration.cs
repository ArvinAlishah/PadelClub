using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class RentalOwnerProfileConfiguration : IEntityTypeConfiguration<RentalOwnerProfile>
{
    public void Configure(EntityTypeBuilder<RentalOwnerProfile> builder)
    {
        builder.ToTable("RentalOwnerProfiles");

        builder.Property(x => x.BusinessName).HasMaxLength(200);
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.ContactNumber).HasMaxLength(20);

        builder.HasOne(x => x.User).WithOne().HasForeignKey<RentalOwnerProfile>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
