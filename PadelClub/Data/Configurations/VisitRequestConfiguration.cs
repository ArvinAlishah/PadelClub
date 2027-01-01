using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class VisitRequestConfiguration : IEntityTypeConfiguration<VisitRequest>
{
    public void Configure(EntityTypeBuilder<VisitRequest> builder)
    {
        builder.ToTable("VisitRequests");

        builder.Property(x => x.Note).HasMaxLength(1000);

        builder.HasOne(x => x.Listing).WithMany(p => p.VisitRequests).HasForeignKey(x => x.ListingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.RequesterUser).WithMany().HasForeignKey(x => x.RequesterUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
