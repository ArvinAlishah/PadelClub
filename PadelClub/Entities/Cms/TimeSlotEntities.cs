namespace PadelClub.Entities;

public class TimeSlotGroup : BaseEntity
{
    public string Title { get; set; } = null!;
    public string Slug { get; set; } = null!;
    public int SortOrder { get; set; }
    public List<TimeSlot> Slots { get; set; } = new();
}

public class TimeSlot : BaseEntity
{
    public int GroupId { get; set; }
    public TimeSlotGroup Group { get; set; } = null!;
    public string Time { get; set; } = null!;
    public string EndTime { get; set; } = null!;
    public string Label { get; set; } = null!;
    public int SortOrder { get; set; }
}
