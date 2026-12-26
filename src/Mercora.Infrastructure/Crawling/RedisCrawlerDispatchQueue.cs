using System.Collections.Concurrent;
using System.Text.Json;
using Mercora.Application.Abstractions;
using Mercora.Application.Crawling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Mercora.Infrastructure.Crawling;

public sealed class RedisCrawlerDispatchQueue : ICrawlerDispatchQueue, IDisposable
{
    private const string FilterInFlightLua = """
        local accepted = {}
        local ttl_ms = tonumber(ARGV[1])
        for i = 1, #KEYS do
            if redis.call('SET', KEYS[i], '1', 'PX', ttl_ms, 'NX') then
                accepted[#accepted + 1] = i
            end
        end
        return accepted
        """;

    private static readonly JsonSerializerOptions SnakeCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly string _prefix;
    private readonly string _ingestionQueueKey;
    private readonly string _processingQueueKey;
    private readonly string _dlqKey;
    private readonly ILogger<RedisCrawlerDispatchQueue> _logger;
    private readonly ConnectionMultiplexer? _redis;
    private readonly IDatabase? _database;

    private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> _fallbackQueues = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _fallbackInFlight = new();

    public RedisCrawlerDispatchQueue(
        IConfiguration configuration,
        ILogger<RedisCrawlerDispatchQueue> logger,
        string keyPrefix = "mercora")
    {
        _logger = logger;
        _prefix = string.IsNullOrWhiteSpace(keyPrefix) ? "mercora" : keyPrefix.Trim().ToLowerInvariant();
        _ingestionQueueKey = $"{_prefix}:scraped_listings_queue";
        _processingQueueKey = $"{_ingestionQueueKey}:processing";
        _dlqKey = $"{_prefix}:scraped_listings_dlq";

        var connectionString = configuration.GetConnectionString("Redis") ?? "localhost:6379";

        try
        {
            var options = ConfigurationOptions.Parse(connectionString);
            options.AbortOnConnectFail = false;
            options.ConnectTimeout = 1500;
            _redis = ConnectionMultiplexer.Connect(options);
            _database = _redis.GetDatabase();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to connect to Redis. Crawler dispatch queue using in-memory fallback.");
            _redis = null;
            _database = null;
        }
    }

    public async Task<bool> EnqueueDiscoveryJobAsync(
        DiscoveryJobPayload job,
        CancellationToken cancellationToken = default)
    {
        var key = DiscoveryKey(job.CrawlerKey);
        var payload = JsonSerializer.Serialize(job, SnakeCaseOptions);

        if (IsRedisAvailable())
        {
            try
            {
                await _database!.ListRightPushAsync(key, payload);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to enqueue discovery job to Redis key {Key}.", key);
            }
        }

        _fallbackQueues.GetOrAdd(key, _ => new ConcurrentQueue<string>()).Enqueue(payload);
        return true;
    }

    public async Task<int> EnqueueRefreshJobsAsync(
        string crawlerKey,
        IReadOnlyList<RefreshJobPayload> jobs,
        CancellationToken cancellationToken = default)
    {
        if (jobs.Count == 0)
        {
            return 0;
        }

        var key = RefreshKey(crawlerKey);
        var payloads = jobs.Select(j => JsonSerializer.Serialize(j, SnakeCaseOptions)).ToArray();

        if (IsRedisAvailable())
        {
            try
            {
                var redisValues = payloads.Select(p => (RedisValue)p).ToArray();
                await _database!.ListRightPushAsync(key, redisValues);
                return jobs.Count;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to enqueue {Count} refresh jobs to Redis key {Key}.", jobs.Count, key);
            }
        }

        var queue = _fallbackQueues.GetOrAdd(key, _ => new ConcurrentQueue<string>());
        foreach (var payload in payloads)
        {
            queue.Enqueue(payload);
        }

        return jobs.Count;
    }

    public async Task<long> GetRefreshQueueDepthAsync(
        string crawlerKey,
        CancellationToken cancellationToken = default)
    {
        return await GetQueueDepthAsync(RefreshKey(crawlerKey));
    }

    public async Task<long> GetDiscoveryQueueDepthAsync(
        string crawlerKey,
        CancellationToken cancellationToken = default)
    {
        return await GetQueueDepthAsync(DiscoveryKey(crawlerKey));
    }

    public async Task<bool> TryMarkListingInFlightAsync(
        Guid listingId,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        if (listingId == Guid.Empty)
        {
            return false;
        }

        if (IsRedisAvailable())
        {
            try
            {
                return await _database!.StringSetAsync(InFlightKey(listingId), "1", ttl, When.NotExists);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to set Redis in-flight marker for listing {ListingId}.", listingId);
            }
        }

        var now = DateTimeOffset.UtcNow;
        if (_fallbackInFlight.TryGetValue(listingId, out var expiresAt) && expiresAt > now)
        {
            return false;
        }

        _fallbackInFlight[listingId] = now.Add(ttl);
        return true;
    }

    public async Task<IReadOnlyList<Guid>> FilterAndMarkInFlightAsync(
        IReadOnlyList<Guid> listingIds,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        if (listingIds.Count == 0)
        {
            return [];
        }

        var distinctIds = listingIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinctIds.Count == 0)
        {
            return [];
        }

        if (IsRedisAvailable())
        {
            try
            {
                var keys = distinctIds.Select(id => (RedisKey)InFlightKey(id)).ToArray();
                var ttlMs = Math.Max(1L, (long)Math.Ceiling(ttl.TotalMilliseconds));
                var result = await _database!.ScriptEvaluateAsync(
                    FilterInFlightLua,
                    keys,
                    [(RedisValue)ttlMs]);

                if (!result.IsNull)
                {
                    var rawIndices = (RedisResult[]?)result ?? [];
                    var acceptedFromRedis = new List<Guid>(rawIndices.Length);
                    foreach (var idxResult in rawIndices)
                    {
                        var oneBased = (int)idxResult;
                        if (oneBased >= 1 && oneBased <= distinctIds.Count)
                        {
                            acceptedFromRedis.Add(distinctIds[oneBased - 1]);
                        }
                    }

                    return acceptedFromRedis;
                }

                return [];
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to batch mark in-flight listings in Redis. Falling back to in-memory tracking.");
            }
        }

        var accepted = new List<Guid>(distinctIds.Count);
        foreach (var id in distinctIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await TryMarkListingInFlightAsync(id, ttl, cancellationToken))
            {
                accepted.Add(id);
            }
        }

        return accepted;
    }

    public async Task<QueueStatusSnapshot> GetQueueStatusAsync(
        IReadOnlyCollection<string> crawlerKeys,
        int pendingMatchCount,
        int manualReviewCount,
        CancellationToken cancellationToken = default)
    {
        var connected = IsRedisAvailable();
        var ingestionDepth = await GetQueueDepthAsync(_ingestionQueueKey);
        var processingDepth = await GetQueueDepthAsync(_processingQueueKey);
        var dlqDepth = await GetQueueDepthAsync(_dlqKey);

        var discoveryDepths = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var refreshDepths = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        foreach (var key in crawlerKeys.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            discoveryDepths[key] = await GetDiscoveryQueueDepthAsync(key, cancellationToken);
            refreshDepths[key] = await GetRefreshQueueDepthAsync(key, cancellationToken);
        }

        return new QueueStatusSnapshot(
            ingestionDepth,
            processingDepth,
            dlqDepth,
            discoveryDepths,
            refreshDepths,
            pendingMatchCount,
            manualReviewCount,
            connected);
    }

    public async Task<IReadOnlyList<DeadLetterItemDto>> PeekDeadLetterAsync(
        int maxCount = 50,
        CancellationToken cancellationToken = default)
    {
        var safeMax = maxCount is < 1 or > 500 ? 50 : maxCount;

        if (IsRedisAvailable())
        {
            try
            {
                var values = await _database!.ListRangeAsync(_dlqKey, 0, safeMax - 1);
                return values.Select(v => ParseDeadLetterEnvelope(v.ToString())).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to peek Redis dead-letter queue {DlqKey}.", _dlqKey);
            }
        }

        if (_fallbackQueues.TryGetValue(_dlqKey, out var queue))
        {
            return queue.Take(safeMax).Select(ParseDeadLetterEnvelope).ToList();
        }

        return [];
    }

    public async Task<int> ReplayDeadLetterAsync(
        int maxCount = 50,
        CancellationToken cancellationToken = default)
    {
        var safeMax = maxCount is < 1 or > 500 ? 50 : maxCount;
        var replayed = 0;

        if (IsRedisAvailable())
        {
            try
            {
                for (var i = 0; i < safeMax; i++)
                {
                    var item = await _database!.ListLeftPopAsync(_dlqKey);
                    if (!item.HasValue)
                    {
                        break;
                    }

                    var envelope = ParseDeadLetterEnvelope(item.ToString());
                    await _database.ListRightPushAsync(_ingestionQueueKey, envelope.RawPayload);
                    replayed++;
                }

                return replayed;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to replay items from Redis dead-letter queue {DlqKey}.", _dlqKey);
            }
        }

        if (_fallbackQueues.TryGetValue(_dlqKey, out var dlq))
        {
            var ingestion = _fallbackQueues.GetOrAdd(_ingestionQueueKey, _ => new ConcurrentQueue<string>());
            for (var i = 0; i < safeMax && dlq.TryDequeue(out var raw); i++)
            {
                var envelope = ParseDeadLetterEnvelope(raw);
                ingestion.Enqueue(envelope.RawPayload);
                replayed++;
            }
        }

        return replayed;
    }

    public void Dispose()
    {
        try
        {
            if (_prefix != "mercora" && IsRedisAvailable())
            {
                var server = _redis!.GetServers().FirstOrDefault(s => s.IsConnected);
                if (server is not null)
                {
                    var keys = server.Keys(pattern: $"{_prefix}:*").ToArray();
                    if (keys.Length > 0)
                    {
                        _database!.KeyDelete(keys);
                    }
                }
            }
        }
        catch
        {
        }

        _redis?.Dispose();
    }

    private bool IsRedisAvailable() => _redis is not null && _redis.IsConnected && _database is not null;

    private string DiscoveryKey(string crawlerKey) => $"{_prefix}:crawl:discovery:{crawlerKey.Trim().ToLowerInvariant()}";

    private string RefreshKey(string crawlerKey) => $"{_prefix}:crawl:refresh:{crawlerKey.Trim().ToLowerInvariant()}";

    private string InFlightKey(Guid listingId) => $"{_prefix}:crawl:inflight:{listingId:N}";

    private async Task<long> GetQueueDepthAsync(string key)
    {
        if (IsRedisAvailable())
        {
            try
            {
                return await _database!.ListLengthAsync(key);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read queue depth for Redis key {Key}.", key);
            }
        }

        return _fallbackQueues.TryGetValue(key, out var queue) ? queue.Count : 0;
    }

    private static DeadLetterItemDto ParseDeadLetterEnvelope(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("raw_payload", out var payloadProp))
            {
                var reason = doc.RootElement.TryGetProperty("reason", out var reasonProp) && reasonProp.ValueKind == JsonValueKind.String
                    ? reasonProp.GetString() ?? "Unknown"
                    : "Unknown";

                DateTimeOffset? failedAt = null;
                if (doc.RootElement.TryGetProperty("failed_at", out var failedProp) &&
                    failedProp.ValueKind == JsonValueKind.String &&
                    DateTimeOffset.TryParse(failedProp.GetString(), out var parsed))
                {
                    failedAt = parsed.ToUniversalTime();
                }

                return new DeadLetterItemDto(reason, failedAt, payloadProp.GetString() ?? raw);
            }
        }
        catch (JsonException)
        {
        }

        return new DeadLetterItemDto("RawEntry", null, raw);
    }
}
