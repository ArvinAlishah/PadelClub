using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Data;

namespace PadelClub.Dtos;

public record WalletDto(decimal Balance, decimal LockedBalance);
public record LedgerItemDto(int Id, LedgerEntryType Type, LedgerDirection Direction, decimal Amount, decimal BalanceAfter,
    string? Description, DateTime CreatedAt);

// جزئیات کامل یک ردیف دفتر؛ فقط برای صاحب کیف پول
public record LedgerEntryDetailDto(int Id, LedgerEntryType Type, LedgerDirection Direction, decimal Amount,
    decimal BalanceAfter, string? ReferenceType, int? ReferenceId, string? IdempotencyKey, string? Description,
    DateTime CreatedAt);

// رسید پرداخت برای نمایش/چاپ؛ هیچ راز درگاهی یا محتوای خام callback در آن نیست
public record PaymentReceiptDto(int PaymentId, string? ReferenceCode, string GatewayKey, decimal AmountToman,
    string Status, string EntityType, int EntityId, DateTime? VerifiedAt, string Summary);
public record TopUpResultDto(int TopUpId, string RedirectUrl);
public record WithdrawalDto(int Id, decimal Amount, string Iban, WithdrawalStatus Status, string? RejectionReason,
    string? TrackingCode, DateTime CreatedAt, DateTime? PaidAt);

public sealed class TopUpDto
{
    [Range(10_000, 50_000_000)] public decimal Amount { get; set; }
}

public sealed class WithdrawalCreateDto
{
    [Range(50_000, 50_000_000)] public decimal Amount { get; set; }
}

public sealed class WithdrawalPaidDto
{
    [Required, MaxLength(100)] public string TrackingCode { get; set; } = null!;
}

public sealed class WithdrawalRejectDto
{
    [Required, MaxLength(1000)] public string Reason { get; set; } = null!;
}
