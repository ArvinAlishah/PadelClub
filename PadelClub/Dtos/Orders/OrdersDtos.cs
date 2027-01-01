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
}
