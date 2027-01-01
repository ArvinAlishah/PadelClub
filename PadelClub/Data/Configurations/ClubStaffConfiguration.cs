using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class ClubStaffConfiguration : IEntityTypeConfiguration<ClubStaff>
{
    public void Configure(EntityTypeBuilder<ClubStaff> builder)
    {
        builder.ToTable("ClubStaffs");

        builder.HasOne(x => x.Club).WithMany().HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.ClubId, x.UserId }).IsUnique();
    }
}
