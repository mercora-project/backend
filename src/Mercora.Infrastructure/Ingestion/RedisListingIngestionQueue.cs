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
    private readonly string _queueKey;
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
        _queueKey = queueKey ?? "mercora:scraped_listings_queue";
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
                    .Select(r => (RedisValue)JsonSerializer.Serialize(r))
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
        var batch = new List<ScrapedListingRecord>();

        if (_redis is not null && _redis.IsConnected && _database is not null)
        {
            try
            {
                var redisValues = await _database.ListLeftPopAsync(_queueKey, maxBatchSize);
                if (redisValues is not null && redisValues.Length > 0)
                {
                    foreach (var val in redisValues)
                    {
                        if (val.HasValue)
                        {
                            var record = JsonSerializer.Deserialize<ScrapedListingRecord>(val.ToString());
                            if (record is not null)
                            {
                                batch.Add(record);
                            }
                        }
                    }

                    if (batch.Count > 0)
                    {
                        return batch;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to dequeue from Redis. Reading from in-memory channel.");
            }
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        while (batch.Count < maxBatchSize)
        {
            if (_fallbackChannel.Reader.TryRead(out var item))
            {
                batch.Add(item);
            }
            else
            {
                if (batch.Count > 0)
                {
                    break;
                }

                try
                {
                    var record = await _fallbackChannel.Reader.ReadAsync(timeoutCts.Token);
                    batch.Add(record);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        return batch;
    }

    public void Dispose()
    {
        try
        {
            if (_redis is not null && _redis.IsConnected && _database is not null && _queueKey != "mercora:scraped_listings_queue")
            {
                _database.KeyDelete(_queueKey);
            }
        }
        catch
        {
        }

        _redis?.Dispose();
    }
}
