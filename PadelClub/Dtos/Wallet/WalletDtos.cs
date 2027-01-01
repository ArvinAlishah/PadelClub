using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Data;

namespace PadelClub.Dtos;

public record WalletDto(decimal Balance, decimal LockedBalance);
public record LedgerItemDto(int Id, LedgerEntryType Type, LedgerDirection Direction, decimal Amount, decimal BalanceAfter,
    string? Description, DateTime CreatedAt);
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
