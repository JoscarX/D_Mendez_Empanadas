using D_Mendez_Empanadas.Web.Contracts;

namespace D_Mendez_Empanadas.Web.Services;

public sealed class SalesException(string message, int status = 400, Quote? quote = null) : Exception(message)
{
    public int Status { get; } = status;
    public Quote? Quote { get; } = quote;
}
