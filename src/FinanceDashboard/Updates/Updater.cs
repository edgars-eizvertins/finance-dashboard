using FinanceDashboard.Sources;
using FinanceDashboard.Storage;
using Microsoft.Extensions.Options;

namespace FinanceDashboard.Updates;

/// <summary>
/// Reads every source once a day, except the few series that are published during the day, which
/// are read every few hours. A failed source is read again every two hours until it works.
/// </summary>
public sealed class Updater(
    SeriesCatalog catalog,
    IEnumerable<ISeriesSource> seriesSources,
    IEnumerable<ICalendarSource> calendarSources,
    DashboardStore store,
    LocalClock clock,
    IOptions<DashboardOptions> options,
    ILogger<Updater> logger)
{
    public static readonly TimeSpan RetryDelay = TimeSpan.FromHours(2);

    /// <summary>
    /// Asks each source for one thing at a time, but does not let a slow source hold up the
    /// others: the ECB portal can take 15 seconds for a single series.
    /// </summary>
    public Task UpdateDueAsync(CancellationToken cancellationToken) => Task.WhenAll(
        [.. seriesSources.Select(s => UpdateSeriesAsync(s, cancellationToken)), UpdateCalendarsAsync(cancellationToken)]);

    private async Task UpdateSeriesAsync(ISeriesSource source, CancellationToken cancellationToken)
    {
        foreach (var series in catalog.All.Where(s => s.Source == source.Kind))
        {
            var oldestAllowed = series.IsReadOften
                ? clock.Now - options.Value.FrequentUpdateInterval
                : LastDailyUpdate();
            await UpdateAsync(series.Id, oldestAllowed, async () =>
                store.SaveSeries(series.Id, await source.FetchAsync(series.SourceKey, cancellationToken), clock.Now),
                cancellationToken);
        }
    }

    private async Task UpdateCalendarsAsync(CancellationToken cancellationToken)
    {
        foreach (var calendar in calendarSources)
        {
            await UpdateAsync(calendar.Id, LastDailyUpdate(), async () =>
            {
                var today = clock.Today;
                store.SaveEvents(calendar.Id, await calendar.FetchAsync(today, cancellationToken), today, clock.Now);
            }, cancellationToken);
        }
    }

    private async Task UpdateAsync(string sourceId, DateTimeOffset oldestAllowed, Func<Task> update, CancellationToken cancellationToken)
    {
        if (!IsDue(store.GetStatus(sourceId), oldestAllowed))
            return;

        try
        {
            await update();
            logger.LogInformation("Updated {Source}", sourceId);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            // Whatever went wrong with one source must not stop the others or lose stored values.
            logger.LogWarning(e, "Could not update {Source}", sourceId);
            store.SaveFailure(sourceId, e.Message, clock.Now);
        }
    }

    /// <summary>The newest moment, today or yesterday, when the daily update was planned.</summary>
    private DateTimeOffset LastDailyUpdate()
    {
        var updateTime = options.Value.DailyUpdateTime;
        var today = clock.AtLocal(clock.Today, updateTime);
        return clock.Now >= today ? today : clock.AtLocal(clock.Today.AddDays(-1), updateTime);
    }

    /// <param name="oldestAllowed">A source whose last success is older than this is read again.</param>
    private bool IsDue(SourceStatus? status, DateTimeOffset oldestAllowed)
    {
        if (status is null)
            return true;
        if (status.LastError is null)
            return status.LastSuccess < oldestAllowed;
        return clock.Now - status.LastAttempt >= RetryDelay;
    }
}
