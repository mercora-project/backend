namespace Mercora.Application.Catalog.GetCanonicalProduct;

public sealed record GetCanonicalProductByIdQuery(Guid Id, string Currency = "AED", string? Country = null);
