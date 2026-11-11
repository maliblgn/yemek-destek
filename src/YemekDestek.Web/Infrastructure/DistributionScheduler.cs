using YemekDestek.Web.Services;

namespace YemekDestek.Web.Infrastructure;

/// <summary>
/// Drives the time-based steps: allocation when a window closes, no-show marking when pickup ends,
/// and the daily retention sweep. Each step is idempotent, so running more than one instance is safe.
/// </summary>
public class DistributionScheduler(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DistributionScheduler> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    private DateOnly? lastRetentionRun;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<DistributionService>().ProcessDueAsync(stoppingToken);

                var today = TurkeyTime.Today(clock);
                if (lastRetentionRun != today && TurkeyTime.NowLocal(clock).Hour >= 3)
                {
                    await scope.ServiceProvider.GetRequiredService<DataRetentionService>().RunRetentionAsync(stoppingToken);
                    lastRetentionRun = today;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Scheduled distribution processing failed; will retry on the next tick.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
