using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record CartHeaderItemDto(int Id, string Kind, string Title, string? ThumbnailUrl, string? ClubName,
    DateTime? StartTime, DateTime? EndTime, int Quantity, decimal UnitPrice, decimal TotalPrice);

public record CartHeaderPreviewDto(int ItemCount, decimal SubtotalAmount, List<CartHeaderItemDto> Items);

public sealed class GuestCartItemDto
{
    public int? CourtId { get; set; }
    public int? ProductId { get; set; }
    public int? ClubId { get; set; }
    public int Quantity { get; set; } = 1;
    public string? Date { get; set; }
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
    public decimal? UnitPrice { get; set; }
    public bool? Available { get; set; }
}

public sealed class CartMergeDto
{
    [MaxLength(100)] public List<GuestCartItemDto> Items { get; set; } = new();
}

public record CartWarningDto(string Code, string Message, int? CourtId = null, string? Date = null,
    string? StartTime = null, int? ProductId = null);

public record CartItemDto(int Id, string Kind, int? CourtId, string? CourtName, string? CityName,
    int? ProductId, string? ProductName, string? ProductImageUrl, int? ClubId, string? ClubName,
    string? Date, DateTime? StartTime, DateTime? EndTime, string? StartTimeLocal, string? EndTimeLocal,
    int Quantity, decimal UnitPrice, decimal QuotedPrice, decimal LineTotal, bool Available, string? WarningCode, string? WarningMessage);

public record CartDto(int Id, decimal Subtotal, List<CartItemDto> Items, List<CartWarningDto> Warnings);

public sealed class CheckoutDto
{
    [MaxLength(500)] public string? DeliveryAddress { get; set; }
}

public record CheckoutResultDto(int OrderId, OrderStatus Status, decimal TotalAmount, string? DeliveryAddress,
    DateTime CreatedAt, DateTime? HoldsExpireAt, List<OrderItemDto> Items, List<OrderCourtSlotDto> CourtSlots);

public record CartRemoveResultDto(int ItemId, decimal Subtotal);

public sealed class CartUpdateQuantityDto
{
    [Required, Range(1, 20)] public int Quantity { get; set; }
}

public record CartPreviewDto(decimal Subtotal, List<CartWarningDto> Warnings, bool CheckoutReady,
    List<OrderItemDto> Items, DateTime? HoldsExpireAt);
