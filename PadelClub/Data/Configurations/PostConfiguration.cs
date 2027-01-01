using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class PostConfiguration : IEntityTypeConfiguration<Post>
{
    public void Configure(EntityTypeBuilder<Post> builder)
    {
        builder.ToTable("Posts");

        builder.Property(x => x.Caption).HasMaxLength(2200);
        builder.Property(x => x.MediaUrl).HasMaxLength(300);

        builder.HasOne(x => x.Author).WithMany(p => p.Posts)
            .HasForeignKey(x => x.AuthorProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.AuthorProfileId, x.CreatedAt });
    }
}
