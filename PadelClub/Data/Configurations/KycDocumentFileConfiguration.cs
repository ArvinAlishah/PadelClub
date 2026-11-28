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

public class KycDocumentFileConfiguration : IEntityTypeConfiguration<KycDocumentFile>
{
    public void Configure(EntityTypeBuilder<KycDocumentFile> builder)
    {
        builder.ToTable("KycDocumentFiles");

        builder.Property(x => x.StorageKey).HasMaxLength(500);

        builder.HasOne(x => x.KycDocument).WithMany(p => p.Files).HasForeignKey(x => x.KycDocumentId).OnDelete(DeleteBehavior.Cascade);
    }
}
