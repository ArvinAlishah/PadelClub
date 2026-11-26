using PadelPlatform.Domain.Common;

namespace PadelClub.Entities.Address
{
    public class Province : BaseEntity
    {
        public string Name { get; set; } = null!;

        public List<City> Cities { get; set; } = new();
    }
}