namespace Mercora.Application.Billing;

public sealed record CreditPackage(
    string Id,
    string Name,
    int Credits,
    decimal PriceAed,
    decimal OriginalPriceAed,
    string Description,
    bool IsFreePromo);
