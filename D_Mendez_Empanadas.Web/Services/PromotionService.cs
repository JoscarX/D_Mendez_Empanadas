using D_Mendez_Empanadas.Data.Entities;
using D_Mendez_Empanadas.Data.Interfaces;
using D_Mendez_Empanadas.Web.Contracts;

namespace D_Mendez_Empanadas.Web.Services;

public sealed class PromotionService(ISalesRepository repository, TimeProvider clock, SalesWriteGate gate)
{
    public async Task<PromotionView[]> List(bool activeOnly, CancellationToken token)
    {
        var promotions = await repository.Promotions(token);
        var now = clock.GetUtcNow();
        return promotions.Select(item => PromotionView.From(item, now))
            .Where(item => !activeOnly || item.Status == PromotionStatus.Active).ToArray();
    }

    public Task<PromotionView> Save(Guid? id, PromotionInput input, CancellationToken token) =>
        gate.Run(async () =>
        {
            var name = input.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || input.Description?.Length > 500)
                throw new SalesException("Revisa el nombre y la descripción.");
            if (input.Type is not { } type || !Enum.IsDefined(type) || input.Value <= 0 ||
                (type == DiscountType.Percentage && input.Value > 100) ||
                input.Value > 1_000_000_000 || decimal.Round(input.Value, 2) != input.Value)
                throw new SalesException("Indica un tipo de descuento válido y un valor de hasta dos decimales.");
            if (input.StartsAt == default || input.EndsAt <= input.StartsAt)
                throw new SalesException("La fecha de finalización debe ser posterior a la de inicio.");

            var productIds = (input.ProductIds ?? []).ToHashSet();
            var categoryIds = (input.CategoryIds ?? []).ToHashSet();
            var products = (await repository.Products(token)).Where(item => productIds.Contains(item.Id)).ToList();
            var categories = (await repository.Categories(token)).Where(item => categoryIds.Contains(item.Id)).ToList();
            if (products.Count + categories.Count == 0 ||
                products.Count != productIds.Count || categories.Count != categoryIds.Count)
                throw new SalesException("Selecciona al menos un producto o categoría existente.");

            var promotion = id.HasValue ? await Find(id.Value, token) :
                new Promotion { Id = Guid.NewGuid(), Name = name, Description = "", Enabled = true };
            promotion.Name = name;
            promotion.Description = input.Description?.Trim() ?? "";
            promotion.Type = type;
            promotion.Value = input.Value;
            promotion.StartsAt = input.StartsAt.ToUniversalTime();
            promotion.EndsAt = input.EndsAt.ToUniversalTime();
            promotion.Products = products;
            promotion.Categories = categories;
            if (!id.HasValue)
                repository.Add(promotion);

            await repository.Save(token);
            return PromotionView.From(promotion, clock.GetUtcNow());
        }, token);

    public Task<PromotionView> SetEnabled(Guid id, bool? enabled, CancellationToken token) =>
        gate.Run(async () =>
        {
            var promotion = await Find(id, token);
            promotion.Enabled = enabled ?? throw new SalesException("Indica el estado de activación.");
            await repository.Save(token);
            return PromotionView.From(promotion, clock.GetUtcNow());
        }, token);

    private async Task<Promotion> Find(Guid id, CancellationToken token) =>
        await repository.FindPromotion(id, token) ?? throw new SalesException("Promoción no encontrada.", 404);
}
