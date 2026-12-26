using Mercora.Application.Abstractions;
using Mercora.Domain.Common;

namespace Mercora.Application.Admin;

public sealed record MergeCanonicalProductsCommand(
    Guid SourceCanonicalProductId,
    Guid TargetCanonicalProductId,
    string? Reason,
    string MergedBy);

public sealed record MergeCanonicalProductsResponse(
    Guid MergeId,
    Guid SourceCanonicalProductId,
    Guid TargetCanonicalProductId,
    int MovedListingsCount,
    int AbsorbedIdentifiersCount,
    DateTimeOffset MergedAt);

public sealed class MergeCanonicalProductsHandler(
    ICanonicalProductMergeService mergeService,
    IProductIndexService productIndexService,
    TimeProvider timeProvider)
{
    public async Task<Result<MergeCanonicalProductsResponse>> HandleAsync(
        MergeCanonicalProductsCommand command,
        CancellationToken cancellationToken)
    {
        if (command.SourceCanonicalProductId == Guid.Empty || command.TargetCanonicalProductId == Guid.Empty)
        {
            return Result.Fail<MergeCanonicalProductsResponse>(Error.Invalid("Source and target canonical product IDs are required."));
        }

        if (command.SourceCanonicalProductId == command.TargetCanonicalProductId)
        {
            return Result.Fail<MergeCanonicalProductsResponse>(Error.Invalid("Cannot merge a canonical product into itself."));
        }

        if (string.IsNullOrWhiteSpace(command.MergedBy))
        {
            return Result.Fail<MergeCanonicalProductsResponse>(Error.Invalid("MergedBy is required."));
        }

        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var result = await mergeService.MergeAsync(command, now, cancellationToken);
        if (result.IsFailure)
        {
            return result;
        }

        try
        {
            await productIndexService.SyncProductsByIdsAsync(
                [command.SourceCanonicalProductId, command.TargetCanonicalProductId],
                cancellationToken);
        }
        catch
        {
        }

        return result;
    }
}
