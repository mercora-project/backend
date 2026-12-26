namespace Mercora.Application.Catalog.GetProductPriceHistory;

public sealed record GetProductPriceHistoryQuery(Guid CanonicalProductId, string Currency = "AED", string? Country = null);
