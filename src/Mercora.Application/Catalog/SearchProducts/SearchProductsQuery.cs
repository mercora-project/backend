namespace Mercora.Application.Catalog.SearchProducts;

public sealed record SearchProductsQuery(
    string? Query,
    string? Brand,
    string? Category,
    int Page = 1,
    int PageSize = 20,
    string Currency = "AED",
    string? Country = null);
