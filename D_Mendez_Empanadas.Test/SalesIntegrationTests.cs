using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using D_Mendez_Empanadas.Data.Context;
using D_Mendez_Empanadas.Data.Entities;
using D_Mendez_Empanadas.Web.Contracts;
using D_Mendez_Empanadas.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace D_Mendez_Empanadas.Test;

public sealed class SalesIntegrationTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed class Shop : WebApplicationFactory<Program>
    {
        public readonly DateTimeOffset Now = new(2026, 11, 30, 16, 0, 0, TimeSpan.Zero);
        private readonly string database = Guid.NewGuid().ToString();
        private readonly string password = Guid.NewGuid().ToString();
        private readonly string storage;
        private readonly string environment;

        public Shop(string storage = "InMemory", string environment = "Test")
        {
            this.storage = storage;
            this.environment = environment;
        }
        public string DatabasePath => Path.Combine(Path.GetTempPath(), database + ".db");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Sales:Storage"] = storage,
                ["Sales:DatabaseName"] = database,
                ["Sales:DeliveryFee"] = "1200",
                ["ConnectionStrings:Sales"] = $"Data Source={DatabasePath};Pooling=False",
                ["Sales:AdministratorName"] = "sprint-test",
                ["Sales:AdministratorPasswordHash"] = new PasswordHasher<string>().HashPassword("sprint-test", password)
            }));
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(new TestClock(Now)));
        }

        public async Task<HttpClient> Open(string? role = null)
        {
            var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
            await Token(client);
            if (role is not null)
            {
                using var response = role == "Customer"
                    ? await client.PostAsync("/api/session/customer", null)
                    : await Send(client, HttpMethod.Post, "/api/session/administrator", new { name = "sprint-test", password });
                Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
                await Token(client, role == "Administrator");
            }
            return client;
        }

        public async Task Seed()
        {
            await using var scope = Services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<DMendezEmpanadasContext>();
            context.Categories.AddRange(new Category { Id = 1, Name = "Clásicas" }, new Category { Id = 2, Name = "Quesos" });
            context.Products.AddRange(
                new Product { Id = 1, CategoryId = 1, Name = "Pino", Description = "", Price = 100 },
                new Product { Id = 2, CategoryId = 1, Name = "Pollo", Description = "", Price = 200 },
                new Product { Id = 3, CategoryId = 2, Name = "Queso", Description = "", Price = 100 });
            await context.SaveChangesAsync();
        }

        public PromotionInput Promotion(string name, DiscountType type = DiscountType.Percentage, decimal value = 10,
            int[]? products = null, int[]? categories = null) =>
            new(name, "Descripción", type, value, Now.AddHours(-1), Now.AddHours(1), products ?? [1], categories ?? []);

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && storage == "Sqlite")
                File.Delete(DatabasePath);
        }
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task HostStartsAndPreservesExampleRoutes()
    {
        using var shop = new Shop();
        using var client = await shop.Open();
        Assert.Contains("D. Méndez", await client.GetStringAsync("/"));
        Assert.Contains("temperatureC", await client.GetStringAsync("/weatherforecast"));
        Assert.Equal("[]", await client.GetStringAsync("/api/TestEntity/GetAllTestEntity"));
        Assert.Contains("checkout", await client.GetStringAsync("/shop.js"));
    }

    [Theory]
    [InlineData("name")]
    [InlineData("dates")]
    [InlineData("percentage")]
    [InlineData("product")]
    [InlineData("category")]
    [InlineData("scope")]
    [InlineData("type")]
    public async Task PromotionRejectsInvalidInput(string invalid)
    {
        using var shop = new Shop();
        await shop.Seed();
        using var admin = await shop.Open("Administrator");
        var input = shop.Promotion("Promoción");
        input = invalid switch
        {
            "name" => input with { Name = " " },
            "dates" => input with { EndsAt = input.StartsAt },
            "percentage" => input with { Value = 101 },
            "product" => input with { ProductIds = [999] },
            "category" => input with { CategoryIds = [999] },
            "scope" => input with { ProductIds = [], CategoryIds = [] },
            _ => input with { Type = null }
        };

        using var response = await Send(admin, HttpMethod.Post, "/api/admin/promotions", input);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PromotionStatesAndEditsReflectInCatalogAndQuotes()
    {
        using var shop = new Shop();
        await shop.Seed();
        using var admin = await shop.Open("Administrator");
        using var customer = await shop.Open("Customer");
        var input = shop.Promotion("Vigente");
        var active = await CreatePromotion(admin, input);
        Assert.Equal(PromotionStatus.Active, active.Status);
        Assert.Equal(PromotionStatus.Scheduled, (await CreatePromotion(admin,
            shop.Promotion("Futura") with { StartsAt = shop.Now.AddMinutes(5) })).Status);
        Assert.Equal(PromotionStatus.Expired, (await CreatePromotion(admin,
            shop.Promotion("Vencida") with { EndsAt = shop.Now })).Status);
        Assert.Equal(10, (await QuoteFor(customer, Cart(Fulfillment.Pickup, new CartItem(1, 1)))).Discount);
        var catalog = await customer.GetFromJsonAsync<JsonElement>("/api/catalog");
        Assert.Equal(active.Id, Assert.Single(catalog.GetProperty("promotions").EnumerateArray()).GetProperty("id").GetGuid());

        using var update = await Send(admin, HttpMethod.Put, $"/api/admin/promotions/{active.Id}",
            input with { Name = "Editada", Value = 20, ProductIds = [], CategoryIds = [1] });
        Assert.Equal("Editada", (await Read<PromotionView>(update)).Name);
        var cart = Cart(Fulfillment.Pickup, new CartItem(2, 1));
        Assert.Equal(40, (await QuoteFor(customer, cart)).Discount);

        using var deactivate = await Send(admin, HttpMethod.Patch, $"/api/admin/promotions/{active.Id}/activation", new { enabled = false });
        Assert.Equal(PromotionStatus.Inactive, (await Read<PromotionView>(deactivate)).Status);
        Assert.Equal(0, (await QuoteFor(customer, cart)).Discount);

        using var activate = await Send(admin, HttpMethod.Patch, $"/api/admin/promotions/{active.Id}/activation", new { enabled = true });
        Assert.Equal(PromotionStatus.Active, (await Read<PromotionView>(activate)).Status);
        Assert.Equal(40, (await QuoteFor(customer, cart)).Discount);
    }

    [Fact]
    public async Task QuoteOptimizesCompatiblePromotionsAndCapsFixedDiscount()
    {
        using var shop = new Shop();
        await shop.Seed();
        using var admin = await shop.Open("Administrator");
        using var customer = await shop.Open("Customer");
        await CreatePromotion(admin, shop.Promotion("Descuento categoría", DiscountType.Fixed, 120, [], [1]));
        await CreatePromotion(admin, shop.Promotion("Pino", DiscountType.Fixed, 75));
        await CreatePromotion(admin, shop.Promotion("Pollo", DiscountType.Percentage, 30, [2]));
        await CreatePromotion(admin, shop.Promotion("Queso", DiscountType.Fixed, 500, [3]));
        var quoted = await QuoteFor(customer, Cart(Fulfillment.Delivery, new CartItem(1, 2), new CartItem(2, 1), new CartItem(3, 2)));

        Assert.Equal(600, quoted.Subtotal);
        Assert.Equal(435, quoted.Discount);
        Assert.Equal(1200, quoted.DeliveryFee);
        Assert.Equal(1365, quoted.Total);
        Assert.Equal(new[] { 60m, 75m, 100m, 200m }, quoted.Discounts.Select(item => item.Amount).Order().ToArray());
        using var invalid = await Send(customer, HttpMethod.Post, "/api/checkout/quote",
            Cart(Fulfillment.Pickup, new CartItem(1, 0)));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Theory]
    [InlineData(PaymentOutcome.Approved, HttpStatusCode.OK)]
    [InlineData(PaymentOutcome.Declined, HttpStatusCode.UnprocessableEntity)]
    [InlineData(PaymentOutcome.Pending, HttpStatusCode.Conflict)]
    public async Task OnlinePaymentMustBeApproved(PaymentOutcome outcome, HttpStatusCode expected)
    {
        using var shop = new Shop();
        await shop.Seed();
        using var customer = await shop.Open("Customer");
        var cart = Cart(Fulfillment.Pickup, new CartItem(1, 1));
        var quote = await QuoteFor(customer, cart);
        var request = new ConfirmInput(Guid.NewGuid(), cart, quote.Revision, null, PaymentMethod.Online, outcome);
        using var response = await Send(customer, HttpMethod.Post, "/api/checkout/confirm", request);
        Assert.Equal(expected, response.StatusCode);
        var orders = await customer.GetFromJsonAsync<OrderView[]>("/api/orders", Json);
        if (outcome == PaymentOutcome.Approved)
        {
            var order = Assert.Single(orders!);
            Assert.Equal(quote.Total, order.Total);
            Assert.Equal(OrderStatus.Received, order.Status);
        }
        else
        {
            Assert.Empty(orders!);
            using var retry = await Send(customer, HttpMethod.Post, "/api/checkout/confirm",
                request with { DevelopmentOutcome = PaymentOutcome.Approved });
            Assert.Equal(OrderStatus.Received, (await Read<OrderView>(retry)).Status);
        }
    }

    [Fact]
    public async Task ProductionDoesNotAcceptSimulatedPayment()
    {
        using var shop = new Shop("Sqlite", "Production");
        await shop.Seed();
        using var customer = await shop.Open("Customer");
        var cart = Cart(Fulfillment.Pickup, new CartItem(1, 1));
        var quote = await QuoteFor(customer, cart);
        using var response = await Send(customer, HttpMethod.Post, "/api/checkout/confirm",
            new ConfirmInput(Guid.NewGuid(), cart, quote.Revision, null, PaymentMethod.Online, PaymentOutcome.Approved));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty((await customer.GetFromJsonAsync<OrderView[]>("/api/orders", Json))!);
    }

    [Fact]
    public async Task SqliteFlowPreservesHistoryAndRejectsConflictingRequests()
    {
        using var shop = new Shop("Sqlite");
        await shop.Seed();
        using var admin = await shop.Open("Administrator");
        using var customer = await shop.Open("Customer");
        using var stranger = await shop.Open("Customer");
        var promotion = await CreatePromotion(admin, shop.Promotion("Activa"));
        var cart = Cart(Fulfillment.Delivery, new CartItem(1, 1));
        var quote = await QuoteFor(customer, cart);
        var attempt = new ConfirmInput(Guid.NewGuid(), cart, quote.Revision, "Pasaje 123", PaymentMethod.OnReceipt, null);
        var requests = await Task.WhenAll(Enumerable.Range(0, 2)
            .Select(_ => Send(customer, HttpMethod.Post, "/api/checkout/confirm", attempt)));
        var order = await Read<OrderView>(requests[0]);
        Assert.Equal(order.Id, (await Read<OrderView>(requests[1])).Id);
        Assert.Equal(OrderStatus.Received, order.Status);
        Assert.Equal(shop.Now, order.Timeline[0].At);
        Assert.All(order.Timeline.Skip(1), step => Assert.Null(step.At));

        using var deactivate = await Send(admin, HttpMethod.Patch, $"/api/admin/promotions/{promotion.Id}/activation",
            new { enabled = false });
        Assert.True(deactivate.IsSuccessStatusCode);
        using var stale = await Send(customer, HttpMethod.Post, "/api/checkout/confirm", attempt with { RequestId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var refreshed = await stale.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, refreshed.GetProperty("quote").GetProperty("discount").GetDecimal());

        var pickupCart = Cart(Fulfillment.Pickup, new CartItem(2, 1));
        var pickup = await Confirm(customer, pickupCart);
        Assert.NotEqual(order.Id, pickup.Id);
        Assert.DoesNotContain(pickup.Timeline, step => step.Status == OrderStatus.OnTheWay);
        using var other = await stranger.GetAsync($"/api/orders/{order.Id}");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        using var denied = await customer.GetAsync("/api/admin/orders");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);

        using var skip = await Transition(admin, order.Id, OrderStatus.OnTheWay);
        Assert.Equal(HttpStatusCode.Conflict, skip.StatusCode);
        var transitions = await Task.WhenAll(Enumerable.Range(0, 2)
            .Select(_ => Transition(admin, order.Id, OrderStatus.Preparing)));
        Assert.Single(transitions, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(transitions, response => response.StatusCode == HttpStatusCode.Conflict);

        using var onTheWay = await Transition(admin, order.Id, OrderStatus.OnTheWay);
        Assert.Equal(OrderStatus.OnTheWay, (await Read<OrderView>(onTheWay)).Status);
        using var delivered = await Transition(admin, order.Id, OrderStatus.Delivered);
        Assert.Equal(OrderStatus.Delivered, (await Read<OrderView>(delivered)).Status);
        using var repeat = await Transition(admin, order.Id, OrderStatus.Delivered);
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);

        using var pickupPreparing = await Transition(admin, pickup.Id, OrderStatus.Preparing);
        Assert.Equal(OrderStatus.Delivered, (await Read<OrderView>(pickupPreparing)).NextStatus);
        using var pickupInvalid = await Transition(admin, pickup.Id, OrderStatus.OnTheWay);
        Assert.Equal(HttpStatusCode.Conflict, pickupInvalid.StatusCode);
        using var pickupDelivered = await Transition(admin, pickup.Id, OrderStatus.Delivered);
        Assert.Equal(OrderStatus.Delivered, (await Read<OrderView>(pickupDelivered)).Status);

        var tracking = await customer.GetFromJsonAsync<OrderView>($"/api/orders/{order.Id}", Json);
        Assert.Equal(quote.Total, tracking!.Total);
        Assert.Equal(quote.Discount, tracking.Discount);
        Assert.All(tracking.Timeline, step => Assert.Equal(shop.Now, step.At));
        var notifications = await customer.GetFromJsonAsync<NotificationView[]>("/api/orders/notifications", Json);
        Assert.Equal(3, notifications!.Count(item => item.OrderId == order.Id));
        Assert.Empty((await stranger.GetFromJsonAsync<NotificationView[]>("/api/orders/notifications", Json))!);

        await using var scope = shop.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<DMendezEmpanadasContext>();
        var saved = await context.Orders.Include(item => item.History).SingleAsync(item => item.Id == order.Id);
        Assert.All(saved.History.Where(item => item.Previous.HasValue), item => Assert.Equal("sprint-test", item.ActorId));
        Assert.True(context.Database.IsSqlite());
        await using var competingScope = shop.Services.CreateAsyncScope();
        var competingContext = competingScope.ServiceProvider.GetRequiredService<DMendezEmpanadasContext>();
        var trackedPickup = await context.Orders.SingleAsync(item => item.Id == pickup.Id);
        var stalePickup = await competingContext.Orders.SingleAsync(item => item.Id == pickup.Id);
        trackedPickup.Status = OrderStatus.Preparing;
        await context.SaveChangesAsync();
        stalePickup.Status = OrderStatus.Received;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => competingContext.SaveChangesAsync());

        var count = await context.Orders.CountAsync();
        var newId = Guid.NewGuid();
        context.Orders.Add(new Order
        {
            Id = newId, CustomerId = saved.CustomerId, RequestId = Guid.NewGuid(), RequestFingerprint = "valid-order"
        });
        context.Orders.Add(new Order
        {
            Id = Guid.NewGuid(), CustomerId = saved.CustomerId, RequestId = saved.RequestId,
            RequestFingerprint = saved.RequestFingerprint
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        Assert.Equal(count, await context.Orders.CountAsync());
        Assert.False(await context.Orders.AnyAsync(item => item.Id == newId));
    }

    [Theory]
    [InlineData("in-memory")]
    [InlineData("missing-connection")]
    [InlineData("memory-connection")]
    [InlineData("demo-catalog")]
    [InlineData("test-payments")]
    [InlineData("invalid-hash")]
    [InlineData("missing-delivery-fee")]
    public void ProductionRejectsInvalidSalesSettings(string invalid)
    {
        var settings = new SalesSettings
        {
            Storage = "Sqlite",
            AdministratorName = "integration",
            AdministratorPasswordHash = new PasswordHasher<string>().HashPassword("integration", Guid.NewGuid().ToString()),
            DeliveryFee = 0
        };
        string? connection = "Data Source=integration.sqlite";
        switch (invalid)
        {
            case "in-memory": settings.Storage = "InMemory"; break;
            case "missing-connection": connection = null; break;
            case "memory-connection": connection = "Data Source=:memory:"; break;
            case "demo-catalog": settings.DemoCatalog = true; break;
            case "test-payments": settings.TestPayments = true; break;
            case "invalid-hash": settings.AdministratorPasswordHash = "invalid"; break;
            case "missing-delivery-fee": settings.DeliveryFee = null; break;
        }

        Assert.Throws<InvalidOperationException>(() => settings.Validate(true, connection));
    }
    private static async Task Token(HttpClient client, bool admin = false)
    {
        var data = await client.GetFromJsonAsync<JsonElement>(admin ? "/api/session?scope=admin" : "/api/session");
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", data.GetProperty("token").GetString());
    }

    private static async Task<HttpResponseMessage> Send<T>(HttpClient client, HttpMethod method, string path, T body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body, options: Json) };
        return await client.SendAsync(request);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private static async Task<PromotionView> CreatePromotion(HttpClient client, PromotionInput input) =>
        await Read<PromotionView>(await Send(client, HttpMethod.Post, "/api/admin/promotions", input));

    private static CartInput Cart(Fulfillment fulfillment, params CartItem[] items) => new(items, fulfillment);

    private static async Task<Quote> QuoteFor(HttpClient client, CartInput input) =>
        await Read<Quote>(await Send(client, HttpMethod.Post, "/api/checkout/quote", input));

    private static async Task<OrderView> Confirm(HttpClient client, CartInput cart)
    {
        var quote = await QuoteFor(client, cart);
        return await Read<OrderView>(await Send(client, HttpMethod.Post, "/api/checkout/confirm",
            new ConfirmInput(Guid.NewGuid(), cart, quote.Revision, null, PaymentMethod.OnReceipt, null)));
    }

    private static Task<HttpResponseMessage> Transition(HttpClient admin, Guid id, OrderStatus status) =>
        Send(admin, HttpMethod.Patch, $"/api/admin/orders/{id}/status", new TransitionInput(status));
}
