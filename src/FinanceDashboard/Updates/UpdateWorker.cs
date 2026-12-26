namespace FinanceDashboard.Updates;

/// <summary>
/// Asks every few minutes whether an update is due. Unlike one long timer, this also catches up
/// after the Pi was off, asleep or running with a wrong clock.
/// </summary>
public sealed class UpdateWorker(Updater updater, TimeProvider time, ILogger<UpdateWorker> logger) : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CheckInterval, time);
        do
        {
            try
            {
                await updater.UpdateDueAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "The update run failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
