using System.Security.Cryptography;
using System.Text.Json;
using D_Mendez_Empanadas.Data.Entities;
using D_Mendez_Empanadas.Data.Interfaces;
using D_Mendez_Empanadas.Web.Contracts;

namespace D_Mendez_Empanadas.Web.Services;

public sealed class PricingService(ISalesRepository repository, TimeProvider clock, SalesSettings settings)
{
    public async Task<Quote> Calculate(CartInput cart, CancellationToken token)
    {
        if (cart.Fulfillment is not { } fulfillment || !Enum.IsDefined(fulfillment))
            throw new SalesException("Selecciona una modalidad de entrega.");

        var items = cart.Items ?? [];
        if (items.Length > 100 || items.Any(item => item is null || item.ProductId < 1 || item.Quantity is < 1 or > 99) ||
            items.DistinctBy(item => item.ProductId).Count() != items.Length)
            throw new SalesException("El carrito contiene productos o cantidades inválidas.");

        var catalog = (await repository.Products(token)).ToDictionary(item => item.Id);
        if (items.Any(item => !catalog.ContainsKey(item.ProductId)))
            throw new SalesException("Un producto del carrito ya no está disponible.");

        var lines = items.OrderBy(item => item.ProductId).Select(item =>
        {
            var product = catalog[item.ProductId];
            var price = Money(product.Price);
            return new QuotedLine(product.Id, product.Name, item.Quantity, price, price * item.Quantity);
        }).ToArray();

        var promotions = await repository.Promotions(token);
        var now = clock.GetUtcNow();
        var discounts = PromotionOptimizer.Select(
            promotions.Where(item => item.StatusAt(now) == PromotionStatus.Active), lines, catalog, token);
        var subtotal = lines.Sum(item => item.Subtotal);
        var discount = discounts.Sum(item => item.Amount);
        var delivery = fulfillment == Fulfillment.Delivery && lines.Length != 0
            ? Money(settings.DeliveryFee ?? 0) : 0;
        var total = subtotal - discount + delivery;
        return new Quote(lines, discounts, subtotal, discount, delivery, total,
            Fingerprint(new { lines, discounts, subtotal, discount, delivery, total, fulfillment }));
    }

    public static string Fingerprint<T>(T value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    internal static decimal Money(decimal value) => Math.Max(0, decimal.Round(value, 2, MidpointRounding.AwayFromZero));
}
