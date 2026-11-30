using D_Mendez_Empanadas.Data.Entities;
using D_Mendez_Empanadas.Web.Contracts;

namespace D_Mendez_Empanadas.Web.Services;

internal static class PromotionOptimizer
{
    private sealed record Candidate(Promotion Promotion, HashSet<int> Products)
    {
        public decimal Discount(decimal basis)
        {
            var value = Promotion.Type == DiscountType.Fixed
                ? Math.Min(basis, Promotion.Value)
                : basis * Promotion.Value / 100;
            return PricingService.Money(value);
        }
    }

    public static QuotedDiscount[] Select(IEnumerable<Promotion> promotions, QuotedLine[] lines,
        IReadOnlyDictionary<int, Product> catalog, CancellationToken token)
    {
        var choices = promotions.OrderBy(item => item.Id)
            .Select(item => new Candidate(item, lines
                .Where(line => line.Subtotal > 0 && item.AppliesTo(catalog[line.ProductId]))
                .Select(line => line.ProductId).ToHashSet()))
            .Where(item => item.Products.Count != 0).ToList();

        var discounts = new List<QuotedDiscount>();
        while (choices.Count != 0)
        {
            var group = new List<Candidate> { choices[0] };
            choices.RemoveAt(0);
            for (var index = 0; index < group.Count; index++)
            {
                var overlaps = choices.Where(item => item.Products.Overlaps(group[index].Products)).ToList();
                group.AddRange(overlaps);
                choices.RemoveAll(overlaps.Contains);
            }

            var affected = lines.Where(line => group.Any(item => item.Products.Contains(line.ProductId))).ToArray();
            discounts.AddRange(BestInGroup(group, affected, token));
        }
        return discounts.OrderBy(item => item.PromotionId).ToArray();
    }

    private static IEnumerable<QuotedDiscount> BestInGroup(List<Candidate> group, QuotedLine[] lines,
        CancellationToken token)
    {
        if (group.Count == 1)
        {
            var candidate = group[0];
            var amount = candidate.Discount(lines.Sum(line => line.Subtotal));
            return amount > 0 ? [ToDiscount(candidate, amount)] : [];
        }

        var eligible = lines.Select(line => Enumerable.Range(0, group.Count)
            .Where(index => group[index].Products.Contains(line.ProductId))
            .OrderByDescending(index => group[index].Discount(line.Subtotal)).ToArray()).ToArray();
        var laterBasis = new decimal[lines.Length + 1, group.Count];
        var laterSubtotal = new decimal[lines.Length + 1];
        for (var line = lines.Length - 1; line >= 0; line--)
        {
            laterSubtotal[line] = laterSubtotal[line + 1] + lines[line].Subtotal;
            for (var promotion = 0; promotion < group.Count; promotion++)
                laterBasis[line, promotion] = laterBasis[line + 1, promotion] +
                    (group[promotion].Products.Contains(lines[line].ProductId) ? lines[line].Subtotal : 0);
        }

        var assigned = new decimal[group.Count];
        var best = new decimal[group.Count];
        var bestTotal = 0m;

        void Allocate(int lineIndex, int option, int units, decimal value)
        {
            token.ThrowIfCancellationRequested();
            if (value > bestTotal)
            {
                bestTotal = value;
                Array.Copy(assigned, best, assigned.Length);
            }
            if (lineIndex == lines.Length)
                return;

            var line = lines[lineIndex];
            if (value + laterSubtotal[lineIndex + 1] + line.UnitPrice * units <= bestTotal)
                return;

            var choices = eligible[lineIndex];
            if (units == 0 || option == choices.Length)
            {
                var next = lineIndex + 1;
                Allocate(next, 0, next == lines.Length ? 0 : lines[next].Quantity, value);
                return;
            }

            var upper = 0m;
            for (var index = 0; index < group.Count; index++)
            {
                var canUseCurrent = Array.IndexOf(choices, index, option) >= 0;
                upper += group[index].Discount(assigned[index] + laterBasis[lineIndex + 1, index] +
                    (canUseCurrent ? line.UnitPrice * units : 0));
            }
            if (upper <= bestTotal)
                return;

            var promotionIndex = choices[option];
            var candidate = group[promotionIndex];
            var baseline = assigned[promotionIndex];
            var baseDiscount = candidate.Discount(baseline);
            var maxUnits = units;
            if (candidate.Promotion.Type == DiscountType.Fixed && baseline + line.UnitPrice * units >= candidate.Promotion.Value)
            {
                var left = Math.Max(0, candidate.Promotion.Value - baseline);
                maxUnits = (int)decimal.Ceiling(left / line.UnitPrice);
            }

            var minimum = option == choices.Length - 1 ? maxUnits : 0;
            for (var count = maxUnits; count >= minimum; count--)
            {
                assigned[promotionIndex] = baseline + line.UnitPrice * count;
                var updated = candidate.Discount(assigned[promotionIndex]);
                Allocate(lineIndex, option + 1, units - count, value + updated - baseDiscount);
            }
            assigned[promotionIndex] = baseline;
        }

        Allocate(0, 0, lines[0].Quantity, 0);
        return group.Select((item, index) => ToDiscount(item, item.Discount(best[index])))
            .Where(item => item.Amount > 0).ToArray();
    }

    private static QuotedDiscount ToDiscount(Candidate candidate, decimal amount) =>
        new(candidate.Promotion.Id, candidate.Promotion.Name, amount);
}
