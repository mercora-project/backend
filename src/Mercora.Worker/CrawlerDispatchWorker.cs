using Mercora.Application.Crawling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mercora.Worker;

public sealed class CrawlerDispatchWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<CrawlerSchedulerOptions> options,
    ILogger<CrawlerDispatchWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var cfg = options.Value;
        if (!cfg.Enabled)
        {
            logger.LogInformation("Crawler Dispatch Worker is disabled via CrawlerScheduler:Enabled=false.");
            return;
        }

        var pollInterval = TimeSpan.FromSeconds(cfg.PollIntervalSeconds < 5 ? 5 : cfg.PollIntervalSeconds);
        logger.LogInformation("Crawler Dispatch Worker started with {Seconds}s poll interval.", pollInterval.TotalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var dispatchService = scope.ServiceProvider.GetRequiredService<CrawlerDispatchService>();
                var result = await dispatchService.RunScheduledCycleAsync(stoppingToken);

                if (result.DiscoveryJobsDispatched > 0 || result.RefreshJobsDispatched > 0 || result.SkippedDueToBackpressure > 0)
                {
                    logger.LogInformation(
                        "Crawler dispatch cycle evaluated {Stores} stores: {Discovery} discovery jobs, {Refresh} refresh jobs, {Skipped} skipped due to backpressure.",
                        result.StoresEvaluated,
                        result.DiscoveryJobsDispatched,
                        result.RefreshJobsDispatched,
                        result.SkippedDueToBackpressure);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error in Crawler Dispatch Worker cycle.");
            }

            try
            {
                await Task.Delay(pollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        logger.LogInformation("Crawler Dispatch Worker stopping.");
    }
}
