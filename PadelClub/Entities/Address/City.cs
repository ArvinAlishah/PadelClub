using PadelPlatform.Domain.Common;

namespace PadelClub.Entities.Address
{
    public class City : BaseEntity
    {
        public string Name { get; set; } = null!;

        public int ProvinceId { get; set; }

        public Province Province { get; set; } = null!;
    }
}