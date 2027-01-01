using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class PostCommentConfiguration : IEntityTypeConfiguration<PostComment>
{
    public void Configure(EntityTypeBuilder<PostComment> builder)
    {
        builder.ToTable("PostComments");

        builder.Property(x => x.Content).HasMaxLength(1000);

        builder.HasOne(x => x.Post).WithMany()
            .HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Author).WithMany()
            .HasForeignKey(x => x.AuthorProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.PostId, x.CreatedAt });
    }
}
