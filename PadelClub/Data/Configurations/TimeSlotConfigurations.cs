using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class TimeSlotGroupConfiguration : IEntityTypeConfiguration<TimeSlotGroup>
{
    public void Configure(EntityTypeBuilder<TimeSlotGroup> builder)
    {
        builder.ToTable("TimeSlotGroups");
        builder.Property(x => x.Title).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => x.Slug).IsUnique();
        builder.HasIndex(x => x.SortOrder);
        builder.HasData(
            new TimeSlotGroup { Id = 1, Title = "صبح", Slug = "morning", SortOrder = 1, IsActive = true },
            new TimeSlotGroup { Id = 2, Title = "ظهر", Slug = "noon", SortOrder = 2, IsActive = true },
            new TimeSlotGroup { Id = 3, Title = "عصر", Slug = "afternoon", SortOrder = 3, IsActive = true },
            new TimeSlotGroup { Id = 4, Title = "شب", Slug = "night", SortOrder = 4, IsActive = true });
    }
}

public class TimeSlotConfiguration : IEntityTypeConfiguration<TimeSlot>
{
    public void Configure(EntityTypeBuilder<TimeSlot> builder)
    {
        builder.ToTable("TimeSlots");
        builder.Property(x => x.Time).HasMaxLength(5).IsRequired();
        builder.Property(x => x.EndTime).HasMaxLength(5).IsRequired();
        builder.Property(x => x.Label).HasMaxLength(50).IsRequired();
        builder.HasOne(x => x.Group).WithMany(g => g.Slots).HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.GroupId, x.Time }).IsUnique();
        builder.HasIndex(x => x.SortOrder);

        var rows = new List<TimeSlot>();
        var defs = new (int GroupId, int[] Hours)[]
        {
            (1, new[] { 6, 7, 8, 9, 10, 11 }),
            (2, new[] { 12, 13, 14, 15 }),
            (3, new[] { 16, 17, 18, 19 }),
            (4, new[] { 20, 21, 22, 23 })
        };
        var id = 1;
        foreach (var (gid, hours) in defs)
        {
            var order = 1;
            foreach (var h in hours)
            {
                rows.Add(new TimeSlot
                {
                    Id = id++, GroupId = gid,
                    Time = $"{h:00}:00", EndTime = $"{(h + 1) % 24:00}:00",
                    Label = $"{h:00}:00 تا {(h + 1) % 24:00}:00",
                    SortOrder = order++, IsActive = true
                });
            }
        }
        builder.HasData(rows);
    }
}
