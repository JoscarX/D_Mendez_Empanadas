namespace D_Mendez_Empanadas.Data.Entities;

public enum Fulfillment { Delivery, Pickup }
public enum PaymentMethod { OnReceipt, Online }
public enum OrderStatus { Received, Preparing, OnTheWay, Delivered }

public sealed class Order
{
    public Guid Id { get; set; }
    public required string CustomerId { get; set; }
    public Guid RequestId { get; set; }
    public required string RequestFingerprint { get; set; }
    public Fulfillment Fulfillment { get; set; }
    public string? Address { get; set; }
    public PaymentMethod Payment { get; set; }
    public string? PaymentReference { get; set; }
    public bool TestPayment { get; set; }
    public OrderStatus Status { get; set; }
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal Total { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<OrderLine> Lines { get; set; } = [];
    public List<OrderDiscount> Discounts { get; set; } = [];
    public List<OrderEvent> History { get; set; } = [];
    public List<OrderNotification> Notifications { get; set; } = [];
}

public sealed class OrderLine
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public required string ProductName { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}

public sealed class OrderDiscount
{
    public int Id { get; set; }
    public Guid PromotionId { get; set; }
    public required string PromotionName { get; set; }
    public decimal Amount { get; set; }
}

public sealed class OrderEvent
{
    public int Id { get; set; }
    public Guid OrderId { get; set; }
    public OrderStatus? Previous { get; set; }
    public OrderStatus Current { get; set; }
    public DateTimeOffset At { get; set; }
    public required string ActorId { get; set; }
}

public sealed class OrderNotification
{
    public int Id { get; set; }
    public Guid OrderId { get; set; }
    public OrderStatus Status { get; set; }
    public DateTimeOffset At { get; set; }
}
