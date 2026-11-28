using System.ComponentModel.DataAnnotations;
using PadelClub.Enums;

namespace PadelClub.Services;

public record ServiceResult<T>(T? Value, int Status = 200, string? Code = null, string? Message = null)
{
    public bool Ok => Code is null;
    public static ServiceResult<T> Success(T value) => new(value);
    public static ServiceResult<T> Fail(int status, string code, string message) => new(default, status, code, message);
}

public record TierDto(int MinHoursBeforeStart, decimal RefundPercent);

public sealed class ExtraSelectionDto
{
    public int ExtraId { get; set; }
    [Range(1, 20)] public int Quantity { get; set; } = 1;
}

public sealed class BookingCreateDto
{
    public int CourtId { get; set; }

    // شروع اسلات به UTC (از لیست اسلات‌های قابل رزرو)
    public DateTime StartTime { get; set; }

    public BookingPaymentMode PaymentMode { get; set; } = BookingPaymentMode.FullPayment;

    // اتصال رزرو به یک مچ (فقط سازنده مچ)
    public int? MatchId { get; set; }

    public List<ExtraSelectionDto>? Extras { get; set; }
}

public sealed class PayDto
{
    public PaymentMethod Method { get; set; } = PaymentMethod.Gateway;

    // خالی = مبلغ لازم برای تأیید (یا باقی‌مانده سهم)
    public decimal? Amount { get; set; }

    // فقط برای Mixed: چقدر از کیف پول (خالی = تا سقف موجودی)
    public decimal? WalletAmount { get; set; }
}

public record PayResultDto(string Status, decimal PaidNow, decimal RemainingForGateway, string? RedirectUrl, int? PaymentId);
