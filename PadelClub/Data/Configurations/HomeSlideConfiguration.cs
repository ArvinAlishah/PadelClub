using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class HomeSlideConfiguration : IEntityTypeConfiguration<HomeSlide>
{
    public void Configure(EntityTypeBuilder<HomeSlide> builder)
    {
        builder.ToTable("HomeSlides");

        builder.Property(x => x.Title).HasMaxLength(200);
        builder.Property(x => x.Subtitle).HasMaxLength(500);
        builder.Property(x => x.ImageUrl).HasMaxLength(1000);
        builder.Property(x => x.LinkUrl).HasMaxLength(1000);
        builder.Property(x => x.ButtonText).HasMaxLength(100);

        builder.HasIndex(x => new { x.IsActive, x.DisplayOrder });
    }
}
