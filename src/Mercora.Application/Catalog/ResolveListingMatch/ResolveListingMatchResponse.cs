using Mercora.Domain.Enums;

namespace Mercora.Application.Catalog.ResolveListingMatch;

public sealed record ResolveListingMatchResponse(
    Guid StoreListingId,
    Guid? CanonicalProductId,
    MatchStatus MatchStatus,
    decimal? MatchConfidence,
    MatchAlgorithm? MatchAlgorithm,
    bool CreatedNewCanonical);
