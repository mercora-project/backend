namespace Mercora.Application.Abstractions;

public sealed record SystemHealthCheckResult(
    bool IsHealthy,
    bool Postgres,
    bool Redis,
    bool Elasticsearch,
    DateTimeOffset TimestampUtc);

public interface ISystemHealthChecker
{
    Task<SystemHealthCheckResult> CheckReadinessAsync(CancellationToken cancellationToken = default);
}
