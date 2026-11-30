namespace PadelClub.Entities
{
    public class Province : BaseEntity
    {
        public string Name { get; set; } = null!;

        public List<City> Cities { get; set; } = new();
    }
}