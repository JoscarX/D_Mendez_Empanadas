using System.ComponentModel.DataAnnotations;
using D_Mendez_Empanadas.Data.Entities;

namespace D_Mendez_Empanadas.Web.Contracts;

public sealed record PromotionInput(
    [Required, StringLength(100)] string Name,
    [StringLength(500)] string? Description,
    DiscountType? Type, decimal Value, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    int[]? ProductIds, int[]? CategoryIds);

public sealed record PromotionView(Guid Id, string Name, string Description, DiscountType Type,
    decimal Value, DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool Enabled,
    PromotionStatus Status, int[] ProductIds, int[] CategoryIds)
{
    public static PromotionView From(Promotion promotion, DateTimeOffset now) =>
        new(promotion.Id, promotion.Name, promotion.Description, promotion.Type, promotion.Value,
            promotion.StartsAt, promotion.EndsAt, promotion.Enabled, promotion.StatusAt(now),
            promotion.Products.Select(item => item.Id).ToArray(),
            promotion.Categories.Select(item => item.Id).ToArray());
}

public sealed record ActivationInput(bool? Enabled);
public sealed record CartItem(int ProductId, int Quantity);
public sealed record CartInput(CartItem[]? Items, Fulfillment? Fulfillment);
public sealed record QuotedLine(int ProductId, string Name, int Quantity, decimal UnitPrice, decimal Subtotal);
public sealed record QuotedDiscount(Guid PromotionId, string Name, decimal Amount);
public sealed record Quote(QuotedLine[] Lines, QuotedDiscount[] Discounts, decimal Subtotal,
    decimal Discount, decimal DeliveryFee, decimal Total, string Revision);

public enum PaymentOutcome { Approved, Declined, Pending }
public sealed record ConfirmInput(Guid RequestId, CartInput Cart, string Revision,
    string? Address, PaymentMethod? Payment, PaymentOutcome? DevelopmentOutcome);
public sealed record TransitionInput(OrderStatus? Status);
public sealed record TimelineStep(OrderStatus Status, DateTimeOffset? At);
public sealed record OrderView(Guid Id, Fulfillment Fulfillment, string? Address, PaymentMethod Payment, bool TestPayment,
    OrderStatus Status, OrderStatus? NextStatus, DateTimeOffset CreatedAt, decimal Subtotal, decimal Discount,
    decimal DeliveryFee, decimal Total, QuotedLine[] Lines, QuotedDiscount[] Discounts, TimelineStep[] Timeline);
public sealed record NotificationView(Guid OrderId, OrderStatus Status, DateTimeOffset At);
