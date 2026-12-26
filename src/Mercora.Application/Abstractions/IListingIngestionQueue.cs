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

    Task<ListingBatchLease> DequeueLeaseAsync(
        int maxBatchSize,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);

    Task AcknowledgeLeaseAsync(
        ListingBatchLease lease,
        CancellationToken cancellationToken = default);

    Task RequeueLeaseAsync(
        ListingBatchLease lease,
        CancellationToken cancellationToken = default);

    Task SendToDeadLetterAsync(
        string rawPayload,
        string reason,
        CancellationToken cancellationToken = default);

    Task<int> RecoverProcessingQueueAsync(
        CancellationToken cancellationToken = default);
}
