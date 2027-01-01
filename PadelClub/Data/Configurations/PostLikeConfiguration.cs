using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class PostLikeConfiguration : IEntityTypeConfiguration<PostLike>
{
    public void Configure(EntityTypeBuilder<PostLike> builder)
    {
        builder.ToTable("PostLikes");

        builder.HasOne(x => x.Post).WithMany()
            .HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<PlayerProfile>().WithMany()
            .HasForeignKey(x => x.AuthorProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.PostId, x.AuthorProfileId }).IsUnique();
    }
}
