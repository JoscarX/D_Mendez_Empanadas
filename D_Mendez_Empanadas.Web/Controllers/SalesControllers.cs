using System.Security.Claims;
using D_Mendez_Empanadas.Data.Interfaces;
using D_Mendez_Empanadas.Web.Contracts;
using D_Mendez_Empanadas.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace D_Mendez_Empanadas.Web.Controllers;

[ApiController]
[Route("api/catalog")]
public sealed class CatalogController(ISalesRepository repository, PromotionService promotions,
    IPaymentProvider payments, SalesSettings settings, IWebHostEnvironment environment) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken token) => Ok(new
    {
        Products = await repository.Products(token),
        Categories = await repository.Categories(token),
        Promotions = await promotions.List(true, token),
        OnlineAvailable = payments.Available,
        TestPayment = payments.IsTest,
        DemoCatalog = environment.IsDevelopment() && settings.DemoCatalog,
        settings.TimeZone,
        settings.Currency, DemoDeliveryFee = environment.IsDevelopment()
    });
}

[ApiController]
[Authorize(Roles = "Administrator")]
[Route("api/admin/promotions")]
public sealed class PromotionsController(PromotionService promotions) : ControllerBase
{
    [HttpGet]
    public Task<PromotionView[]> List(CancellationToken token) => promotions.List(false, token);

    [HttpPost]
    public Task<PromotionView> Create(PromotionInput input, CancellationToken token) =>
        promotions.Save(null, input, token);

    [HttpPut("{id:guid}")]
    public Task<PromotionView> Update(Guid id, PromotionInput input, CancellationToken token) =>
        promotions.Save(id, input, token);

    [HttpPatch("{id:guid}/activation")]
    public Task<PromotionView> Activate(Guid id, ActivationInput input, CancellationToken token) =>
        promotions.SetEnabled(id, input.Enabled, token);
}

[ApiController]
[Route("api/checkout")]
public sealed class CheckoutController(PricingService pricing, OrderService orders) : ControllerBase
{
    [HttpPost("quote")]
    public Task<Quote> Quote(CartInput input, CancellationToken token) => pricing.Calculate(input, token);

    [Authorize(Roles = "Customer")]
    [HttpPost("confirm")]
    public Task<OrderView> Confirm(ConfirmInput input, CancellationToken token) =>
        orders.Confirm(User.FindFirstValue(ClaimTypes.NameIdentifier)!, input, token);
}

[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/orders")]
public sealed class OrdersController(OrderService orders) : ControllerBase
{
    private string Customer => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public Task<OrderView[]> List(CancellationToken token) => orders.List(Customer, token);

    [HttpGet("{id:guid}")]
    public Task<OrderView> Get(Guid id, CancellationToken token) => orders.Get(id, Customer, token);

    [HttpGet("notifications")]
    public Task<NotificationView[]> Notifications(CancellationToken token) => orders.Notifications(Customer, token);
}

[ApiController]
[Authorize(Roles = "Administrator")]
[Route("api/admin/orders")]
public sealed class AdminOrdersController(OrderService orders) : ControllerBase
{
    [HttpGet]
    public Task<OrderView[]> List(CancellationToken token) => orders.List(null, token);

    [HttpGet("{id:guid}")]
    public Task<OrderView> Get(Guid id, CancellationToken token) => orders.Get(id, null, token);

    [HttpPatch("{id:guid}/status")]
    public Task<OrderView> Update(Guid id, TransitionInput input, CancellationToken token) =>
        orders.Transition(id, input.Status, User.FindFirstValue(ClaimTypes.NameIdentifier)!, token);
}
