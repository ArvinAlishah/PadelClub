namespace PadelClub.Entities;

public class PlayerSportPreference : BaseEntity
{
    public int PlayerProfileId { get; set; }
    public PlayerProfile PlayerProfile { get; set; } = null!;
    public int SportId { get; set; }
    public Sport Sport { get; set; } = null!;
    public PlayerSkillLevel? SkillLevel { get; set; }
    public string AttributesJson { get; set; } = "{}";
}

