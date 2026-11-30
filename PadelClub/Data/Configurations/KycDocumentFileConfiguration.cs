using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;
using PadelClub.Enums;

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
