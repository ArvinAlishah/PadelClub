namespace PadelClub.Enums;

public enum ProductCategory
{
    Racket = 1,
    Ball = 2,
    Apparel = 3,
    Accessory = 4,
    Other = 5
}

public enum OrderStatus
{
    Pending = 1,
    Paid = 2,
    Delivered = 3,
    Cancelled = 4,
    Refunded = 5,
    PartiallyPaid = 6,
    Expired = 7
}

public enum InventoryReservationStatus
{
    Active = 1,
    Consumed = 2,
    Released = 3
}
