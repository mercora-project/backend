using Mercora.Application.Crawling;

namespace Mercora.Application.Abstractions;

public interface ICrawlerDispatchQueue
{
    Task<bool> EnqueueDiscoveryJobAsync(
        DiscoveryJobPayload job,
        CancellationToken cancellationToken = default);

    Task<int> EnqueueRefreshJobsAsync(
        string crawlerKey,
        IReadOnlyList<RefreshJobPayload> jobs,
        CancellationToken cancellationToken = default);

    Task<long> GetRefreshQueueDepthAsync(
        string crawlerKey,
        CancellationToken cancellationToken = default);

    Task<long> GetDiscoveryQueueDepthAsync(
        string crawlerKey,
        CancellationToken cancellationToken = default);

    Task<bool> TryMarkListingInFlightAsync(
        Guid listingId,
        TimeSpan ttl,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> FilterAndMarkInFlightAsync(
        IReadOnlyList<Guid> listingIds,
        TimeSpan ttl,
        CancellationToken cancellationToken = default);

    Task<QueueStatusSnapshot> GetQueueStatusAsync(
        IReadOnlyCollection<string> crawlerKeys,
        int pendingMatchCount,
        int manualReviewCount,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DeadLetterItemDto>> PeekDeadLetterAsync(
        int maxCount = 50,
        CancellationToken cancellationToken = default);

    Task<int> ReplayDeadLetterAsync(
        int maxCount = 50,
        CancellationToken cancellationToken = default);
}
