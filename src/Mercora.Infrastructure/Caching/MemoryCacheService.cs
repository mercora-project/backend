using System.Collections.Concurrent;
using Mercora.Application.Abstractions;

namespace Mercora.Infrastructure.Caching;

public sealed class MemoryCacheService : ICacheService
{
    private sealed record CacheEntry(object Value, DateTimeOffset ExpiresAt);

    private readonly ConcurrentDictionary<string, CacheEntry> _cache = new();

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(key, out var entry))
        {
            if (entry.ExpiresAt > DateTimeOffset.UtcNow)
            {
                return Task.FromResult<T?>((T)entry.Value);
            }

            _cache.TryRemove(key, out _);
        }

        return Task.FromResult<T?>(default);
    }

    public Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
    {
        var duration = ttl ?? TimeSpan.FromMinutes(5);
        var expiresAt = DateTimeOffset.UtcNow.Add(duration);

        if (value is not null)
        {
            _cache[key] = new CacheEntry(value, expiresAt);
        }

        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        _cache.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
