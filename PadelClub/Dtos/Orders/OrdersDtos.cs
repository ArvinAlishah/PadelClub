using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Data;

namespace PadelClub.Dtos;

public record OrderItemDto(int ProductId, string Name, int Quantity, decimal UnitPrice);
public record OrderCourtSlotDto(int CourtId, string CourtName, int CourtBookingId, DateTime StartTime, DateTime EndTime, decimal Price);
public record OrderDto(int Id, OrderStatus Status, decimal TotalAmount, string? DeliveryAddress, DateTime CreatedAt,
    DateTime? PaidAt, List<OrderItemDto> Items, List<OrderCourtSlotDto>? CourtSlots = null);
public record OrderPayResultDto(string Status, string? RedirectUrl);

public sealed class OrderLineDto
{
    public int ProductId { get; set; }
    [Range(1, 20)] public int Quantity { get; set; } = 1;
}

public sealed class OrderCreateDto
{
    [Required, MinLength(1), MaxLength(20)] public List<OrderLineDto> Items { get; set; } = new();
    [Required, MaxLength(500)] public string DeliveryAddress { get; set; } = null!;
}

public sealed class OrderPayDto
{
    // فقط Wallet یا Gateway؛ سفارش پرداخت ترکیبی ندارد
    public PaymentMethod Method { get; set; } = PaymentMethod.Gateway;

    // کلید درگاه انتخابی (Zarinpal/SnappPay/DigiPay/Sandbox)؛ خالی = پیش‌فرض
    public string? Gateway { get; set; }
}

// ---------- پرداخت گروهی (دنگی) ----------
public sealed class CreateGroupPaymentDto
{
    [Required] public int OrderId { get; set; }
    [Required] public GroupPaymentSplitType SplitType { get; set; } = GroupPaymentSplitType.Equal;

    // شناسهٔ کاربران پرداخت‌کننده (بدون سازنده)
    public List<int> ParticipantUserIds { get; set; } = new();

    // برای Custom: دیکشنری userId -> مبلغ؛ جمع باید دقیقاً برابر کل باشد
    public Dictionary<int, decimal>? CustomShares { get; set; }
}

public sealed class GroupShareDto
{
    public int UserId { get; set; }
    public decimal ShareAmount { get; set; }
    public string Status { get; set; } = null!;
    public DateTime? PaidAt { get; set; }
}

public sealed class GroupPaymentDto
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public string Status { get; set; } = null!;
    public string SplitType { get; set; } = null!;
    public decimal TotalAmount { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? InvitationToken { get; set; }
    public List<GroupShareDto> Participants { get; set; } = new();
}

public sealed class SharePayInitiationDto
{
    public int GroupPaymentId { get; set; }
    public decimal ShareAmount { get; set; }
    public string Gateway { get; set; } = null!;
    public string AuthoritySeed { get; set; } = null!;
}

public record PaymentMethodDto(string Key, string DisplayName, bool Enabled);

// پاسخ عمومی صفحهٔ دعوت‌نامه (بدون توکن): فقط اطلاعات لازم برای پرداخت سهم خودِ دعوت‌شونده؛
// شامل شناسهٔ کاربران یا جزئیات پرداخت سایر شرکت‌کننده‌ها نیست
public sealed class InviteeGroupPaymentDto
{
    public int OrderId { get; set; }
    public string Status { get; set; } = null!;

    // خلاصهٔ سفارش بدون دادهٔ شخصی (تعداد قلم، تعداد زمین و مبلغ کل)
    public int ItemCount { get; set; }
    public int CourtSlotCount { get; set; }
    public decimal TotalAmount { get; set; }

    public DateTime ExpiresAt { get; set; }

    // فقط اگر درخواست‌دهنده با JWT وارد شده باشد پر می‌شود
    public decimal? MyShareAmount { get; set; }
    public string? MyShareStatus { get; set; }
}

// وضعیت یک تراکنش پرداخت؛ هیچ راز درگاهی یا محتوای خام callback در آن نیست
public sealed class PaymentStatusDto
{
    public int PaymentId { get; set; }
    public string EntityType { get; set; } = null!;
    public int EntityId { get; set; }
    public string GatewayKey { get; set; } = null!;
    public string Status { get; set; } = null!;

    // واحد پول: تومان
    public decimal AmountToman { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public bool CanRetry { get; set; }
    public string? ReferenceCode { get; set; }
}
