using System.Text.Json;
using System.Threading.Channels;
using Mercora.Application.Abstractions;
using Mercora.Application.Ingestion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Mercora.Infrastructure.Ingestion;

public sealed class RedisListingIngestionQueue : IListingIngestionQueue, IDisposable
{
    private const string DefaultQueueKey = "mercora:scraped_listings_queue";
    private const string DefaultDlqKey = "mercora:scraped_listings_dlq";

    private const string DequeueLeaseLua = """
        local items = {}
        local max = tonumber(ARGV[1])
        for i = 1, max do
            local item = redis.call('LMOVE', KEYS[1], KEYS[2], 'LEFT', 'RIGHT')
            if not item then break end
            items[#items + 1] = item
        end
        return items
        """;

    private const string RequeueLeaseLua = """
        local n = tonumber(ARGV[1])
        local items = redis.call('LRANGE', KEYS[1], 0, n - 1)
        if #items > 0 then
            redis.call('LTRIM', KEYS[1], #items, -1)
            for i = #items, 1, -1 do
                redis.call('LPUSH', KEYS[2], items[i])
            end
        end
        return #items
        """;

    private const string RecoverProcessingLua = """
        local count = 0
        while true do
            local item = redis.call('LMOVE', KEYS[1], KEYS[2], 'RIGHT', 'LEFT')
            if not item then break end
            count = count + 1
        end
        return count
        """;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly string _queueKey;
    private readonly string _processingKey;
    private readonly string _dlqKey;
    private readonly Channel<ScrapedListingRecord> _fallbackChannel = Channel.CreateUnbounded<ScrapedListingRecord>();
    private readonly ILogger<RedisListingIngestionQueue> _logger;
    private readonly ConnectionMultiplexer? _redis;
    private readonly IDatabase? _database;

    public RedisListingIngestionQueue(
        IConfiguration configuration,
        ILogger<RedisListingIngestionQueue> logger,
        string? queueKey = null)
    {
        _logger = logger;
        _queueKey = queueKey ?? DefaultQueueKey;
        _processingKey = $"{_queueKey}:processing";
        _dlqKey = _queueKey == DefaultQueueKey ? DefaultDlqKey : $"{_queueKey}:dlq";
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
            _logger.LogWarning(ex, "Failed to connect to Redis. Ingestion queue using in-memory channel fallback.");
            _redis = null;
            _database = null;
        }
    }

    public async Task EnqueueBatchAsync(
        IEnumerable<ScrapedListingRecord> records,
        CancellationToken cancellationToken = default)
    {
        var recordList = records.ToList();
        if (recordList.Count == 0)
        {
            return;
        }

        if (_redis is not null && _redis.IsConnected && _database is not null)
        {
            try
            {
                var values = recordList
                    .Select(r => (RedisValue)JsonSerializer.Serialize(r, SerializerOptions))
                    .ToArray();

                await _database.ListRightPushAsync(_queueKey, values);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to enqueue to Redis. Falling back to in-memory channel.");
            }
        }

        foreach (var r in recordList)
        {
            await _fallbackChannel.Writer.WriteAsync(r, cancellationToken);
        }
    }

    public async Task<IReadOnlyList<ScrapedListingRecord>> DequeueBatchAsync(
        int maxBatchSize,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var lease = await DequeueLeaseAsync(maxBatchSize, timeout, cancellationToken);
        await AcknowledgeLeaseAsync(lease, cancellationToken);
        return lease.Records;
    }

    public async Task<ListingBatchLease> DequeueLeaseAsync(
        int maxBatchSize,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        if (maxBatchSize <= 0)
        {
            return new ListingBatchLease([], 0, FromRedis: false);
        }

        if (_redis is not null && _redis.IsConnected && _database is not null)
        {
            RedisResult? luaResult = null;
            var redisReadSucceeded = false;

            try
            {
                luaResult = await _database.ScriptEvaluateAsync(
                    DequeueLeaseLua,
                    [(RedisKey)_queueKey, (RedisKey)_processingKey],
                    [(RedisValue)maxBatchSize]);
                redisReadSucceeded = true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to dequeue lease from Redis. Reading from in-memory channel.");
            }

            if (redisReadSucceeded && luaResult is not null && !luaResult.IsNull)
            {
                var rawItems = (RedisResult[]?)luaResult ?? [];
                if (rawItems.Length > 0)
                {
                    var validRecords = new List<ScrapedListingRecord>(rawItems.Length);

                    foreach (var item in rawItems)
                    {
                        var rawPayload = item.ToString() ?? string.Empty;
                        try
                        {
                            var record = JsonSerializer.Deserialize<ScrapedListingRecord>(rawPayload, SerializerOptions);
                            if (record is null)
                            {
                                await SendToDeadLetterAsync(rawPayload, "DeserializedNull", cancellationToken);
                                continue;
                            }

                            validRecords.Add(record);
                        }
                        catch (JsonException ex)
                        {
                            _logger.LogWarning(ex, "Malformed JSON payload moved to dead-letter queue.");
                            await SendToDeadLetterAsync(rawPayload, $"JsonException: {ex.Message}", cancellationToken);
                        }
                    }

                    return new ListingBatchLease(validRecords, rawItems.Length, FromRedis: true);
                }
            }
        }

        var fallbackBatch = new List<ScrapedListingRecord>();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        while (fallbackBatch.Count < maxBatchSize)
        {
            if (_fallbackChannel.Reader.TryRead(out var item))
            {
                fallbackBatch.Add(item);
            }
            else
            {
                if (fallbackBatch.Count > 0)
                {
                    break;
                }

                try
                {
                    var record = await _fallbackChannel.Reader.ReadAsync(timeoutCts.Token);
                    fallbackBatch.Add(record);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        return new ListingBatchLease(fallbackBatch, fallbackBatch.Count, FromRedis: false);
    }

    public async Task AcknowledgeLeaseAsync(
        ListingBatchLease lease,
        CancellationToken cancellationToken = default)
    {
        if (!lease.FromRedis || lease.RawItemCount <= 0)
        {
            return;
        }

        if (_redis is not null && _redis.IsConnected && _database is not null)
        {
            try
            {
                await _database.ListTrimAsync(_processingKey, lease.RawItemCount, -1);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to acknowledge lease of {Count} items in Redis processing queue.", lease.RawItemCount);
            }
        }
    }

    public async Task RequeueLeaseAsync(
        ListingBatchLease lease,
        CancellationToken cancellationToken = default)
    {
        if (!lease.FromRedis)
        {
            foreach (var r in lease.Records)
            {
                await _fallbackChannel.Writer.WriteAsync(r, cancellationToken);
            }

            return;
        }

        if (lease.RawItemCount <= 0)
        {
            return;
        }

        if (_redis is not null && _redis.IsConnected && _database is not null)
        {
            try
            {
                await _database.ScriptEvaluateAsync(
                    RequeueLeaseLua,
                    [(RedisKey)_processingKey, (RedisKey)_queueKey],
                    [(RedisValue)lease.RawItemCount]);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to requeue lease of {Count} items from Redis processing queue.", lease.RawItemCount);
            }
        }
    }

    public async Task SendToDeadLetterAsync(
        string rawPayload,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (_redis is not null && _redis.IsConnected && _database is not null)
        {
            try
            {
                var envelope = JsonSerializer.Serialize(new
                {
                    reason,
                    failed_at = DateTimeOffset.UtcNow,
                    raw_payload = rawPayload
                });

                await _database.ListRightPushAsync(_dlqKey, envelope);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to push malformed payload to Redis dead-letter queue {DlqKey}.", _dlqKey);
            }
        }

        _logger.LogWarning("Dead-letter payload ({Reason}) dropped because Redis is unavailable.", reason);
    }

    public async Task<int> RecoverProcessingQueueAsync(CancellationToken cancellationToken = default)
    {
        if (_redis is null || !_redis.IsConnected || _database is null)
        {
            return 0;
        }

        try
        {
            var result = await _database.ScriptEvaluateAsync(
                RecoverProcessingLua,
                [(RedisKey)_processingKey, (RedisKey)_queueKey]);

            return result.IsNull ? 0 : (int)result;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to recover items from Redis processing queue {ProcessingKey}.", _processingKey);
            return 0;
        }
    }

    public void Dispose()
    {
        try
        {
            if (_redis is not null && _redis.IsConnected && _database is not null && _queueKey != DefaultQueueKey)
            {
                _database.KeyDelete([_queueKey, _processingKey, _dlqKey]);
            }
        }
        catch
        {
        }

        _redis?.Dispose();
    }
}
