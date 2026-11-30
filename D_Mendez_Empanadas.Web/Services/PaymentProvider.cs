using D_Mendez_Empanadas.Web.Contracts;

namespace D_Mendez_Empanadas.Web.Services;

public sealed record PaymentRequest(string Reference, decimal Amount, PaymentOutcome? DevelopmentOutcome);
public sealed record PaymentResult(string Reference, decimal Amount, PaymentOutcome Outcome);

public interface IPaymentProvider
{
    bool Available { get; }
    bool IsTest { get; }
    Task<PaymentResult> Confirm(PaymentRequest request, CancellationToken token);
}

public sealed class DevelopmentPaymentProvider : IPaymentProvider
{
    public bool Available => true;
    public bool IsTest => true;

    public Task<PaymentResult> Confirm(PaymentRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (request.DevelopmentOutcome is not { } outcome || !Enum.IsDefined(outcome))
            throw new SalesException("Selecciona el resultado del pago de prueba.");

        return Task.FromResult(new PaymentResult(request.Reference, request.Amount, outcome));
    }
}

public sealed class UnavailablePaymentProvider : IPaymentProvider
{
    public bool Available => false;
    public bool IsTest => false;

    public Task<PaymentResult> Confirm(PaymentRequest request, CancellationToken token) =>
        throw new SalesException("El pago en línea no está disponible.");
}
