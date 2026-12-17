using Mercora.Application.Abstractions;

namespace Mercora.Application.Tests.Fakes;

public sealed class FakeCacheService : ICacheService
{
    public Dictionary<string, object> Storage { get; } = [];
    public int SetCallCount { get; private set; }

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        if (Storage.TryGetValue(key, out var val))
        {
            return Task.FromResult<T?>((T)val);
        }

        return Task.FromResult<T?>(default);
    }

    public Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
    {
        SetCallCount++;
        if (value is not null)
        {
            Storage[key] = value;
        }

        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        Storage.Remove(key);
        return Task.CompletedTask;
    }
}
