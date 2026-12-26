using Mercora.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mercora.Infrastructure.Search;

public sealed class SearchIndexInitializerHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<SearchIndexInitializerHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var indexService = scope.ServiceProvider.GetRequiredService<IProductIndexService>();
            await indexService.EnsureIndexCreatedAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to initialize Elasticsearch index on startup.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
