using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class PlayerFavoriteConfiguration : IEntityTypeConfiguration<PlayerFavorite>
{
    public void Configure(EntityTypeBuilder<PlayerFavorite> builder)
    {
        builder.ToTable("PlayerFavorites");

        builder.HasOne(x => x.PlayerProfile).WithMany()
            .HasForeignKey(x => x.PlayerProfileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Club).WithMany()
            .HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Court).WithMany()
            .HasForeignKey(x => x.CourtId).OnDelete(DeleteBehavior.Restrict);

        // یکتایی به تفکیک نوع: کاربر نمی‌تواند همان باشگاه یا همان زمین را دو بار ذخیره کند
        builder.HasIndex(x => new { x.PlayerProfileId, x.ClubId }).IsUnique()
            .HasFilter("[ClubId] IS NOT NULL");
        builder.HasIndex(x => new { x.PlayerProfileId, x.CourtId }).IsUnique()
            .HasFilter("[CourtId] IS NOT NULL");

        builder.HasIndex(x => x.PlayerProfileId);
    }
}
