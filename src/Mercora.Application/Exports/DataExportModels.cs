namespace Mercora.Application.Exports;

public sealed record CatalogExportQuery(
    string Format = "csv",
    string? Country = null,
    string? Brand = null,
    string? Category = null,
    string Currency = "AED",
    bool InStockOnly = false,
    int Limit = 10000);

public sealed record MarketChangesExportQuery(
    string Format = "csv",
    DateTimeOffset? Since = null,
    string? EventType = null,
    string? Country = null,
    string? Brand = null,
    string Currency = "AED",
    int Limit = 10000);
