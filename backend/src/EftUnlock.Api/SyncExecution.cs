using System.Diagnostics;
using EftUnlock.Infrastructure;
using EftUnlock.Infrastructure.Sync;
using Microsoft.Extensions.Options;

namespace EftUnlock.Api;

public interface ISyncExecutionCoordinator
{
    Task<SyncOutcome?> TryRunAsync(GameMode gameMode, string trigger, CancellationToken cancellationToken);
}

public sealed class SyncExecutionCoordinator(IServiceScopeFactory scopes, ILogger<SyncExecutionCoordinator> logger) : ISyncExecutionCoordinator
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<SyncOutcome?> TryRunAsync(GameMode gameMode, string trigger, CancellationToken cancellationToken)
    {
        if (!await gate.WaitAsync(0, cancellationToken)) return null;
        var timer = Stopwatch.StartNew();
        try
        {
            logger.LogInformation("Sync execution for {GameMode} started; trigger {SyncTrigger}", gameMode.ToSourceValue(), trigger);
            await using var scope = scopes.CreateAsyncScope();
            var outcome = await scope.ServiceProvider.GetRequiredService<SyncService>().RunAsync(gameMode, cancellationToken);
            if (outcome.Status == "Failed")
                logger.LogWarning("Sync execution {SyncRunId} for {GameMode} failed after {DurationMs} ms; trigger {SyncTrigger}", outcome.SyncRunId, gameMode.ToSourceValue(), timer.ElapsedMilliseconds, trigger);
            else
                logger.LogInformation("Sync execution {SyncRunId} for {GameMode} completed with {SyncStatus} after {DurationMs} ms; trigger {SyncTrigger}", outcome.SyncRunId, gameMode.ToSourceValue(), outcome.Status, timer.ElapsedMilliseconds, trigger);
            return outcome;
        }
        finally { gate.Release(); }
    }
}

public sealed class ScheduledSyncService(ISyncExecutionCoordinator coordinator, IOptions<SyncScheduleOptions> options,
    ILogger<ScheduledSyncService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            logger.LogInformation("Scheduled synchronization is disabled");
            return;
        }
        logger.LogInformation("Scheduled synchronization enabled every {SyncInterval}; initial delay {InitialDelay}", settings.Interval, settings.InitialDelay);
        try
        {
            if (settings.InitialDelay > TimeSpan.Zero) await Task.Delay(settings.InitialDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    foreach (var mode in GameModes.All)
                    {
                        var result = await coordinator.TryRunAsync(mode, "scheduled", stoppingToken);
                        if (result is null)
                        {
                            logger.LogInformation("Scheduled synchronization skipped because another sync is running");
                            break;
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception error) { logger.LogError("Scheduled synchronization failed with {ErrorType}", error.GetType().Name); }
                await Task.Delay(settings.Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
