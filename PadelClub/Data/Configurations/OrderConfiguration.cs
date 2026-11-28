using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Entities.Address;
using PadelClub.Entities.Identity;
using PadelClub.Entities.Math;
using PadelClub.Enums;
using PadelPlatform.Domain.Entities;
using PadelPlatform.Domain.Entities.Identity;
using PadelPlatform.Domain.Enums;

namespace PadelClub.Data.Configurations;

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");

        builder.Property(x => x.DeliveryAddress).HasMaxLength(500);
        builder.Property(x => x.Gateway).HasMaxLength(50);
        builder.Property(x => x.Authority).HasMaxLength(100);
        builder.Property(x => x.TrackingCode).HasMaxLength(100);

        builder.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Club>().WithMany().HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Restrict);
    }
}
