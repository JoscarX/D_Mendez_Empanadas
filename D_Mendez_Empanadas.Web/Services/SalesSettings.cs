using System.Buffers.Binary;
using Microsoft.Data.Sqlite;

namespace D_Mendez_Empanadas.Web.Services;

public sealed class SalesSettings
{
    public string? Storage { get; set; }
    public string? DatabaseName { get; set; }
    public string? AdministratorName { get; set; }
    public string? AdministratorPasswordHash { get; set; }
    public decimal? DeliveryFee { get; set; }
    public string Currency { get; set; } = "DOP";
    public string TimeZone { get; set; } = "America/Santo_Domingo";
    public bool DemoCatalog { get; set; }
    public bool TestPayments { get; set; }

    public void Validate(bool restricted, string? connection)
    {
        if (Storage is not ("Sqlite" or "InMemory"))
            throw new InvalidOperationException("Sales:Storage debe ser InMemory o Sqlite.");
        if (Currency != "DOP" || TimeZone != "America/Santo_Domingo")
            throw new InvalidOperationException("Configura DOP y la zona horaria America/Santo_Domingo.");
        if (DeliveryFee is < 0 || (DeliveryFee.HasValue && decimal.Round(DeliveryFee.Value, 2) != DeliveryFee.Value))
            throw new InvalidOperationException("Sales:DeliveryFee debe ser un importe no negativo con hasta dos decimales.");
        if (restricted && (!DeliveryFee.HasValue || Storage != "Sqlite" || DemoCatalog || TestPayments))
            throw new InvalidOperationException("Se requiere SQLite, un costo de entrega explícito y desactivar los datos y pagos de prueba.");

        if (Storage == "Sqlite" && !IsDurableConnection(connection))
            throw new InvalidOperationException("ConnectionStrings:Sales debe indicar un archivo SQLite escribible y persistente.");

        var hasAdmin = !string.IsNullOrWhiteSpace(AdministratorName) || !string.IsNullOrWhiteSpace(AdministratorPasswordHash);
        if ((restricted || hasAdmin) && (string.IsNullOrWhiteSpace(AdministratorName) ||
            AdministratorName.Length > 100 || !IsPasswordHash(AdministratorPasswordHash)))
            throw new InvalidOperationException("Configura el usuario administrativo y un hash generado por la aplicación.");
    }

    private static bool IsDurableConnection(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
            return false;

        try
        {
            var sqlite = new SqliteConnectionStringBuilder(connection);
            var source = sqlite.DataSource.Trim();
            return sqlite.Mode is SqliteOpenMode.ReadWriteCreate or SqliteOpenMode.ReadWrite &&
                source.Length > 0 && !source.StartsWith(':') &&
                !source.StartsWith("file:", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsPasswordHash(string? encoded)
    {
        Span<byte> bytes = stackalloc byte[61];
        return encoded is not null && Convert.TryFromBase64String(encoded, bytes, out var length) &&
            length == bytes.Length && bytes[0] == 1 &&
            BinaryPrimitives.ReadUInt32BigEndian(bytes[1..5]) == 2 &&
            BinaryPrimitives.ReadUInt32BigEndian(bytes[5..9]) == 100_000 &&
            BinaryPrimitives.ReadUInt32BigEndian(bytes[9..13]) == 16;
    }
}
