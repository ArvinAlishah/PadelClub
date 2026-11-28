using PadelClub.Enums;
using PadelPlatform.Domain.Common;
using PadelPlatform.Domain.Entities.Identity;

namespace PadelClub.Entities;

// احراز هویت فروشندگان و مالکین (حقیقی/حقوقی)
public class KycDocument : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public KycType Type { get; set; }
    public KycStatus Status { get; set; }

    // حقیقی
    public string? FullName { get; set; }
    public string? NationalCode { get; set; }

    // حقوقی
    public string? CompanyName { get; set; }
    public string? CompanyNationalId { get; set; }
    public string? RepresentativeName { get; set; }

    // شبا برای تسویه و برداشت
    public string? Iban { get; set; }

    public string? RejectionReason { get; set; }

    public DateTime SubmittedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public int? ReviewedByUserId { get; set; }

    public List<KycDocumentFile> Files { get; set; } = new();
}
