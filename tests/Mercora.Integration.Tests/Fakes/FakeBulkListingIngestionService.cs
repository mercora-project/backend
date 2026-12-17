using Mercora.Application.Abstractions;
using Mercora.Application.Ingestion;

namespace Mercora.Integration.Tests.Fakes;

public sealed class FakeBulkListingIngestionService : IBulkListingIngestionService
{
    public List<ScrapedListingRecord> IngestedRecords { get; } = [];
    public int IngestBatchCallCount { get; private set; }

    public Task<BulkListingIngestionResult> IngestBatchAsync(
        IReadOnlyList<ScrapedListingRecord> records,
        CancellationToken cancellationToken = default)
    {
        IngestBatchCallCount++;
        IngestedRecords.AddRange(records);

        return Task.FromResult(new BulkListingIngestionResult(
            TotalProcessed: records.Count,
            NewListingsCreated: records.Count,
            ExistingListingsUpdated: 0,
            PricesConfirmed: 0,
            PricePeriodsOpened: records.Count));
    }
}
