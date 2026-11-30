using D_Mendez_Empanadas.Data.Entities;

namespace D_Mendez_Empanadas.Data.Interfaces;

public interface ISalesRepository
{
    Task<List<Product>> Products(CancellationToken token);
    Task<List<Category>> Categories(CancellationToken token);
    Task<List<Promotion>> Promotions(CancellationToken token);
    Task<Promotion?> FindPromotion(Guid id, CancellationToken token);
    Task<List<Order>> Orders(string? customerId, CancellationToken token);
    Task<Order?> FindOrder(Guid id, CancellationToken token);
    Task<Order?> FindConfirmation(string customerId, Guid requestId, CancellationToken token);
    void Add(Promotion promotion);
    void Add(Order order);
    Task Save(CancellationToken token);
}
