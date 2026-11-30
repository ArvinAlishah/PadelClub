using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class ClubStatusHistoryConfiguration : IEntityTypeConfiguration<ClubStatusHistory>
{
    public void Configure(EntityTypeBuilder<ClubStatusHistory> builder)
    {
        builder.ToTable("ClubStatusHistories");

        builder.Property(x => x.Reason).HasMaxLength(1000);

        builder.HasOne(x => x.Club).WithMany().HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
