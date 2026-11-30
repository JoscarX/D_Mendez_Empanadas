namespace D_Mendez_Empanadas.Data.Entities;

public enum DiscountType { Percentage, Fixed }
public enum PromotionStatus { Active, Scheduled, Inactive, Expired }

public sealed class Promotion
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public DiscountType Type { get; set; }
    public decimal Value { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public bool Enabled { get; set; }
    public List<Product> Products { get; set; } = [];
    public List<Category> Categories { get; set; } = [];

    public PromotionStatus StatusAt(DateTimeOffset time)
    {
        if (time >= EndsAt)
            return PromotionStatus.Expired;
        if (!Enabled)
            return PromotionStatus.Inactive;
        return time < StartsAt ? PromotionStatus.Scheduled : PromotionStatus.Active;
    }

    public bool AppliesTo(Product product) =>
        Products.Any(item => item.Id == product.Id) ||
        Categories.Any(item => item.Id == product.CategoryId);
}
