namespace Mercora.Application.Crawling;

public sealed record DiscoveryJobPayload(
    Guid JobId,
    string JobType,
    Guid StoreId,
    string CrawlerKey,
    string StoreName,
    string Domain,
    string CountryCode,
    string Currency,
    string TriggeredBy,
    DateTimeOffset DispatchedAt);

public sealed record RefreshJobPayload(
    Guid JobId,
    string JobType,
    Guid ListingId,
    Guid StoreId,
    string CrawlerKey,
    string StoreSku,
    string Url,
    string CountryCode,
    string Currency,
    DateTimeOffset LastCrawledAt,
    string TriggeredBy,
    DateTimeOffset DispatchedAt);

public sealed record QueueStatusSnapshot(
    long IngestionQueueDepth,
    long ProcessingQueueDepth,
    long DeadLetterQueueDepth,
    IReadOnlyDictionary<string, long> DiscoveryQueueDepths,
    IReadOnlyDictionary<string, long> RefreshQueueDepths,
    int PendingMatchCount,
    int ManualReviewCount,
    bool RedisConnected);

public sealed record DeadLetterItemDto(
    string Reason,
    DateTimeOffset? FailedAt,
    string RawPayload);

public sealed record CrawlerDispatchCycleResult(
    int DiscoveryJobsDispatched,
    int RefreshJobsDispatched,
    int StoresEvaluated,
    int SkippedDueToBackpressure);
