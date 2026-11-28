using PadelClub.Enums;
using PadelPlatform.Domain.Common;

namespace PadelClub.Entities;

// فایل مدارک KYC - در Storage خصوصی نگهداری می‌شود
public class KycDocumentFile : BaseEntity
{
    public int KycDocumentId { get; set; }
    public KycDocument KycDocument { get; set; } = null!;

    public KycFileType FileType { get; set; }

    // کلید فایل در Storage خصوصی (نه URL عمومی)
    public string StorageKey { get; set; } = null!;

    public DateTime UploadedAt { get; set; }
}
