using System.Text.Json;
using Mercora.Application.Abstractions;
using Mercora.Infrastructure.Persistence;
using Mercora.Infrastructure.Search;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Mercora.Infrastructure.Health;

public sealed class RedisHealthConnection : IDisposable
{
    private static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(2);
    private readonly Lazy<ConnectionMultiplexer?> _multiplexer;

    public RedisHealthConnection(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Redis") ?? "localhost:6379";
        _multiplexer = new Lazy<ConnectionMultiplexer?>(() =>
        {
            try
            {
                var options = ConfigurationOptions.Parse(connectionString);
                options.AbortOnConnectFail = false;
                options.ConnectTimeout = (int)PingTimeout.TotalMilliseconds;
                options.SyncTimeout = (int)PingTimeout.TotalMilliseconds;
                options.AsyncTimeout = (int)PingTimeout.TotalMilliseconds;
                return ConnectionMultiplexer.Connect(options);
            }
            catch
            {
                return null;
            }
        });
    }

    public async Task<bool> PingAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var mux = _multiplexer.Value;
            if (mux is null || !mux.IsConnected)
            {
                return false;
            }

            var latency = await mux.GetDatabase().PingAsync().WaitAsync(PingTimeout, cancellationToken);
            return latency >= TimeSpan.Zero;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_multiplexer.IsValueCreated)
        {
            _multiplexer.Value?.Dispose();
        }
    }
}

public sealed class SystemHealthChecker(
    AppDbContext dbContext,
    RedisHealthConnection redisConnection,
    IOptions<ElasticsearchOptions> elasticsearchOptions,
    TimeProvider timeProvider) : ISystemHealthChecker
{
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(2);

    private static readonly HttpClient HttpClient = new(
        new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) },
        disposeHandler: true)
    {
        Timeout = CheckTimeout
    };

    public async Task<SystemHealthCheckResult> CheckReadinessAsync(CancellationToken cancellationToken = default)
    {
        var postgresTask = CheckPostgresAsync(cancellationToken);
        var redisTask = redisConnection.PingAsync(cancellationToken);
        var elasticTask = CheckElasticsearchAsync(cancellationToken);

        await Task.WhenAll(postgresTask, redisTask, elasticTask);

        var postgres = postgresTask.Result;
        var redis = redisTask.Result;
        var elastic = elasticTask.Result;

        return new SystemHealthCheckResult(
            postgres && redis && elastic,
            postgres,
            redis,
            elastic,
            timeProvider.GetUtcNow().ToUniversalTime());
    }

    private async Task<bool> CheckPostgresAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(CheckTimeout);
            return await dbContext.Database.CanConnectAsync(cts.Token);
        }
        catch
        {
            return false;
        }
    }

    private async Task<bool> CheckElasticsearchAsync(CancellationToken cancellationToken)
    {
        try
        {
            var baseUri = elasticsearchOptions.Value.Uri.TrimEnd('/');
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(CheckTimeout);
            using var response = await HttpClient.GetAsync($"{baseUri}/_cluster/health", cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token);
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("status", out var statusProp) ||
                statusProp.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            var status = statusProp.GetString();
            return string.Equals(status, "green", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "yellow", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
