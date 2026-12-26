using Mercora.Application.Alerts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mercora.Worker;

public sealed class AlertDispatchWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<AlertDispatchWorker> logger) : BackgroundService
{
    private const int MaxPeriodsPerCycle = 200;
    private const int MaxDeliveriesPerCycle = 50;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Alert Dispatch Worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            var saturated = false;

            try
            {
                using var scope = scopeFactory.CreateScope();
                var processingService = scope.ServiceProvider.GetRequiredService<AlertProcessingService>();

                var evalResult = await processingService.EvaluatePendingPeriodsAsync(MaxPeriodsPerCycle, stoppingToken);
                var dispatchResult = await processingService.DispatchDueDeliveriesAsync(MaxDeliveriesPerCycle, stoppingToken);

                saturated = evalResult.PeriodsScanned >= MaxPeriodsPerCycle ||
                            dispatchResult.Attempted >= MaxDeliveriesPerCycle;

                if (evalResult.DeliveriesCreated > 0 || dispatchResult.Attempted > 0)
                {
                    logger.LogInformation(
                        "Alert cycle: scanned {Periods} periods ({Created} deliveries created), dispatched {Attempted} ({Delivered} delivered, {Failed} failed, {DeadLettered} dead-lettered).",
                        evalResult.PeriodsScanned,
                        evalResult.DeliveriesCreated,
                        dispatchResult.Attempted,
                        dispatchResult.Delivered,
                        dispatchResult.Failed,
                        dispatchResult.DeadLettered);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error in Alert Dispatch Worker loop.");
            }

            if (saturated)
            {
                continue;
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        logger.LogInformation("Alert Dispatch Worker stopping.");
    }
}
