using Mercora.Application.Ingestion;

namespace Mercora.Application.Abstractions;

public interface IBulkListingIngestionService
{
    Task<BulkListingIngestionResult> IngestBatchAsync(
        IReadOnlyList<ScrapedListingRecord> records,
        CancellationToken cancellationToken = default);
}
