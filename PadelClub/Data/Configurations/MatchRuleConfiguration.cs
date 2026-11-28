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

public class MatchRuleConfiguration : IEntityTypeConfiguration<MatchRule>
{
    public void Configure(EntityTypeBuilder<MatchRule> builder)
    {
        builder.ToTable("MatchRules");

        builder.Property(x => x.Description).HasMaxLength(2000);

        builder.HasOne(x => x.Match).WithOne(p => p.Rule).HasForeignKey<MatchRule>(x => x.MatchId).OnDelete(DeleteBehavior.Cascade);
    }
}
