using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// درصد کمیسیون - سراسری (ClubId خالی) یا اختصاصی باشگاه
public class CommissionRule : BaseEntity
{
    public int? ClubId { get; set; }
    public Club? Club { get; set; }

    public decimal Percent { get; set; }

    public DateTime EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }

    public int SetByUserId { get; set; }
}
