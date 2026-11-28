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

public class CourtTimeSlotConfiguration : IEntityTypeConfiguration<CourtTimeSlot>
{
    public void Configure(EntityTypeBuilder<CourtTimeSlot> builder)
    {
        builder.ToTable("CourtTimeSlots");

        builder.HasOne(x => x.Court).WithMany(p => p.TimeSlots).HasForeignKey(x => x.CourtId).OnDelete(DeleteBehavior.Restrict);

        // جلوگیری از رزرو دوبل یک زمین در یک زمان
        builder.HasIndex(x => new { x.CourtId, x.StartTime }).IsUnique();
    }
}
