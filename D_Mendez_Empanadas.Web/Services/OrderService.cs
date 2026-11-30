using D_Mendez_Empanadas.Data.Entities;
using D_Mendez_Empanadas.Data.Interfaces;
using D_Mendez_Empanadas.Web.Contracts;
using Microsoft.EntityFrameworkCore;

namespace D_Mendez_Empanadas.Web.Services;

public sealed class OrderService(ISalesRepository repository, PricingService pricing, IPaymentProvider payments,
    TimeProvider clock, SalesWriteGate gate)
{
    public Task<OrderView> Confirm(string customer, ConfirmInput input, CancellationToken token) =>
        gate.Run(async () =>
        {
            if (input.RequestId == Guid.Empty || input.Cart is null || input.Cart.Items is not { Length: > 0 } ||
                input.Payment is not { } payment || !Enum.IsDefined(payment))
                throw new SalesException("Completa el carrito y selecciona un método de pago.");

            var address = input.Cart.Fulfillment == Fulfillment.Delivery ? input.Address?.Trim() : null;
            if (input.Cart.Fulfillment == Fulfillment.Delivery && (string.IsNullOrWhiteSpace(address) || address.Length > 250))
                throw new SalesException("Indica una dirección de entrega de hasta 250 caracteres.");

            var fingerprint = PricingService.Fingerprint(new
            {
                Items = input.Cart.Items.OrderBy(item => item?.ProductId),
                input.Cart.Fulfillment,
                input.Revision,
                address,
                payment
            });
            var previous = await repository.FindConfirmation(customer, input.RequestId, token);
            if (previous is not null)
            {
                if (previous.RequestFingerprint != fingerprint)
                    throw new SalesException("La confirmación ya corresponde a otro pedido.", 409);
                return View(previous);
            }

            var quote = await pricing.Calculate(input.Cart, token);
            if (quote.Revision != input.Revision)
                throw new SalesException("El importe del pedido cambió. Revisa el resumen y vuelve a confirmar.", 409, quote);

            var paymentReference = await ConfirmPayment(customer, input, quote.Total, token);
            var now = clock.GetUtcNow();
            var order = new Order
            {
                Id = Guid.NewGuid(),
                CustomerId = customer,
                RequestId = input.RequestId,
                RequestFingerprint = fingerprint,
                Fulfillment = input.Cart.Fulfillment!.Value,
                Address = address,
                Payment = payment,
                PaymentReference = paymentReference,
                TestPayment = payment == PaymentMethod.Online && payments.IsTest,
                Status = OrderStatus.Received,
                CreatedAt = now,
                Subtotal = quote.Subtotal,
                Discount = quote.Discount,
                DeliveryFee = quote.DeliveryFee,
                Total = quote.Total,
                Lines = quote.Lines.Select(item => new OrderLine
                {
                    ProductId = item.ProductId, ProductName = item.Name, Quantity = item.Quantity, UnitPrice = item.UnitPrice
                }).ToList(),
                Discounts = quote.Discounts.Select(item => new OrderDiscount
                {
                    PromotionId = item.PromotionId, PromotionName = item.Name, Amount = item.Amount
                }).ToList(),
                History = [new OrderEvent { Current = OrderStatus.Received, At = now, ActorId = customer }]
            };
            repository.Add(order);
            await repository.Save(token);
            return View(order);
        }, token);

    private async Task<string?> ConfirmPayment(string customer, ConfirmInput input, decimal total, CancellationToken token)
    {
        if (input.Payment != PaymentMethod.Online)
            return null;
        if (!payments.Available)
            throw new SalesException("El pago en línea no está disponible.");

        var reference = PricingService.Fingerprint(new { customer, input.RequestId, input.Revision });
        var result = await payments.Confirm(new PaymentRequest(reference, total, input.DevelopmentOutcome), token);
        if (result.Reference != reference || result.Amount != total)
            throw new SalesException("No se pudo verificar el importe o la referencia del pago.", 409);
        if (result.Outcome == PaymentOutcome.Pending)
            throw new SalesException("El pago está pendiente. El carrito sigue disponible.", 409);
        if (result.Outcome != PaymentOutcome.Approved)
            throw new SalesException("El pago fue rechazado. El carrito sigue disponible.", 422);
        return result.Reference;
    }

    public async Task<OrderView[]> List(string? customer, CancellationToken token) =>
        (await repository.Orders(customer, token)).Select(View).ToArray();

    public async Task<OrderView> Get(Guid id, string? customer, CancellationToken token) =>
        View(await Find(id, customer, token));

    public async Task<NotificationView[]> Notifications(string customer, CancellationToken token) =>
        (await repository.Orders(customer, token))
            .SelectMany(order => order.Notifications.Select(item => new NotificationView(order.Id, item.Status, item.At)))
            .OrderByDescending(item => item.At).ToArray();

    public Task<OrderView> Transition(Guid id, OrderStatus? status, string admin, CancellationToken token) =>
        gate.Run(async () =>
        {
            var order = await Find(id, null, token);
            var next = Next(order);
            if (!next.HasValue || status != next)
                throw new SalesException("La transición solicitada ya no está disponible.", 409);

            var now = clock.GetUtcNow();
            order.History.Add(new OrderEvent { Previous = order.Status, Current = next.Value, ActorId = admin, At = now });
            order.Status = next.Value;
            order.Notifications.Add(new OrderNotification { Status = next.Value, At = now });

            try
            {
                await repository.Save(token);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new SalesException("Otro administrador actualizó el pedido. Vuelve a cargarlo.", 409);
            }
            return View(order);
        }, token);

    private async Task<Order> Find(Guid id, string? customer, CancellationToken token)
    {
        var order = await repository.FindOrder(id, token);
        if (order is null || (customer is not null && order.CustomerId != customer))
            throw new SalesException("Pedido no encontrado.", 404);
        return order;
    }

    private static OrderStatus[] Sequence(Fulfillment fulfillment) => fulfillment == Fulfillment.Pickup
        ? [OrderStatus.Received, OrderStatus.Preparing, OrderStatus.Delivered]
        : [OrderStatus.Received, OrderStatus.Preparing, OrderStatus.OnTheWay, OrderStatus.Delivered];

    private static OrderStatus? Next(Order order)
    {
        var steps = Sequence(order.Fulfillment);
        var index = Array.IndexOf(steps, order.Status) + 1;
        return index < steps.Length ? steps[index] : null;
    }

    private static OrderView View(Order order)
    {
        var reached = order.History.OrderBy(item => item.At).ThenBy(item => item.Id)
            .Select(item => new TimelineStep(item.Current, item.At)).ToArray();
        var reachedStates = reached.Select(item => item.Status).ToHashSet();
        var timeline = reached.Concat(Sequence(order.Fulfillment)
            .Where(status => !reachedStates.Contains(status)).Select(status => new TimelineStep(status, null))).ToArray();
        var lines = order.Lines.OrderBy(item => item.ProductId).Select(item =>
            new QuotedLine(item.ProductId, item.ProductName, item.Quantity, item.UnitPrice, item.UnitPrice * item.Quantity)).ToArray();
        return new OrderView(order.Id, order.Fulfillment, order.Address, order.Payment, order.TestPayment, order.Status, Next(order),
            order.CreatedAt, order.Subtotal, order.Discount, order.DeliveryFee, order.Total, lines,
            order.Discounts.Select(item => new QuotedDiscount(item.PromotionId, item.PromotionName, item.Amount)).ToArray(),
            timeline);
    }
}
