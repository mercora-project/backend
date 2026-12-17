namespace Mercora.Application.Catalog.ResolveListingMatch;

public sealed record ResolveListingMatchCommand(
    Guid StoreListingId,
    string? EanOrUpc = null,
    string? Model = null,
    string? Mpn = null,
    string? CategoryPath = null);
