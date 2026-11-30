using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data.Configurations;

public class ListingImageConfiguration : IEntityTypeConfiguration<ListingImage>
{
    public void Configure(EntityTypeBuilder<ListingImage> builder)
    {
        builder.ToTable("ListingImages");

        builder.Property(x => x.ImageUrl).HasMaxLength(1000);

        builder.HasOne(x => x.Listing).WithMany(p => p.Images).HasForeignKey(x => x.ListingId).OnDelete(DeleteBehavior.Cascade);
    }
}
