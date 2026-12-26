using Mercora.Application.Admin;
using Mercora.Domain.Common;

namespace Mercora.Application.Abstractions;

public interface ICanonicalProductMergeService
{
    Task<Result<MergeCanonicalProductsResponse>> MergeAsync(
        MergeCanonicalProductsCommand command,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<bool> AddExclusionIfMissingAsync(
        Guid storeListingId,
        Guid canonicalProductId,
        string? reason,
        DateTimeOffset now,
        CancellationToken cancellationToken);
}
