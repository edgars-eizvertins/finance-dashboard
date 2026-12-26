using FinanceDashboard.Storage;

namespace FinanceDashboard.Dashboard;

/// <summary>Decides whether a stored value can still be shown as current. Null means that it can.</summary>
public static class Freshness
{
    public const string NotLoaded = "Not loaded yet.";

    private static readonly TimeSpan MaxTimeWithoutSuccess = TimeSpan.FromDays(3);

    public static string? StaleReason(SeriesDefinition series, StoredSeries stored, SourceStatus? status, LocalClock clock)
    {
        if (StaleReason(status, clock) is { } reason)
            return reason;
        if (stored.Observations.Count == 0)
            return "No data yet.";

        var newest = stored.Observations[^1].Date;
        var periodEnd = series.IsMonthly ? newest.AddMonths(1).AddDays(-1) : newest;
        return clock.Today.DayNumber - periodEnd.DayNumber > series.MaxAgeDays
            ? $"The source has nothing newer than {Format.Period(series, newest)}, which is older than expected."
            : null;
    }

    public static string? StaleReason(SourceStatus? status, LocalClock clock)
    {
        if (status is null)
            return NotLoaded;
        if (status.LastError is not null)
        {
            var kept = status.LastSuccess is { } success
                ? $"Showing what was stored on {Format.Time(clock.ToLocal(success))}."
                : "Nothing is stored yet.";
            return $"The last update failed ({status.LastError.TrimEnd('.')}). {kept}";
        }

        return clock.Now - status.LastSuccess > MaxTimeWithoutSuccess
            ? $"Not updated since {Format.Time(clock.ToLocal(status.LastSuccess!.Value))}."
            : null;
    }
}
