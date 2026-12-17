using Mercora.Application.Ingestion;

namespace Mercora.Application.Abstractions;

public interface IListingIngestionQueue
{
    Task EnqueueBatchAsync(
        IEnumerable<ScrapedListingRecord> records,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ScrapedListingRecord>> DequeueBatchAsync(
        int maxBatchSize,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}
