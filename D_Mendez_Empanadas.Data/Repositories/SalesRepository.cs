using D_Mendez_Empanadas.Data.Context;
using D_Mendez_Empanadas.Data.Entities;
using D_Mendez_Empanadas.Data.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace D_Mendez_Empanadas.Data.Repositories;

public sealed class SalesRepository(DMendezEmpanadasContext context) : ISalesRepository
{
    private IQueryable<Promotion> PromotionDetails =>
        context.Promotions.Include(item => item.Products).Include(item => item.Categories);

    private IQueryable<Order> OrderDetails =>
        context.Orders.Include(item => item.Lines).Include(item => item.Discounts)
            .Include(item => item.History).Include(item => item.Notifications).AsSplitQuery();

    public Task<List<Product>> Products(CancellationToken token) =>
        context.Products.OrderBy(item => item.Id).ToListAsync(token);

    public Task<List<Category>> Categories(CancellationToken token) =>
        context.Categories.OrderBy(item => item.Id).ToListAsync(token);

    public Task<List<Promotion>> Promotions(CancellationToken token) =>
        PromotionDetails.AsSplitQuery().OrderBy(item => item.Name).ThenBy(item => item.Id).ToListAsync(token);

    public Task<Promotion?> FindPromotion(Guid id, CancellationToken token) =>
        PromotionDetails.AsSplitQuery().SingleOrDefaultAsync(item => item.Id == id, token);

    public async Task<List<Order>> Orders(string? customerId, CancellationToken token)
    {
        var query = customerId is null ? OrderDetails : OrderDetails.Where(item => item.CustomerId == customerId);
        return (await query.ToListAsync(token)).OrderByDescending(item => item.CreatedAt).ToList();
    }

    public Task<Order?> FindOrder(Guid id, CancellationToken token) =>
        OrderDetails.SingleOrDefaultAsync(item => item.Id == id, token);

    public Task<Order?> FindConfirmation(string customerId, Guid requestId, CancellationToken token) =>
        OrderDetails.SingleOrDefaultAsync(item => item.CustomerId == customerId && item.RequestId == requestId, token);

    public void Add(Promotion promotion) => context.Promotions.Add(promotion);

    public void Add(Order order) => context.Orders.Add(order);

    public Task Save(CancellationToken token) => context.SaveChangesAsync(token);
}
