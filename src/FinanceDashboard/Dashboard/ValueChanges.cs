using FinanceDashboard.Sources;

namespace FinanceDashboard.Dashboard;

/// <summary>The changes written next to a value: the last step, and the one over the chart's period.</summary>
public static class ValueChanges
{
    public static IEnumerable<string> Lines(SeriesSnapshot series, DateOnly today, ChartPeriod period)
    {
        if (series.Latest is not { } latest)
            yield break;

        var definition = series.Definition;
        var previous = series.Previous;
        if (definition == SeriesCatalog.DepositRate)
        {
            // It is the same on most days, so the last real change says more than the day before.
            if (WeeklySummary.LastChange(series.Stored.Observations) is { } last)
                yield return $"{Format.Change(definition, last.Before, latest.Value)} on {Format.Date(last.Date)}";
            previous = null;
        }

        if (previous is { } before)
            yield return Since(before);

        // The first value in the chart, so that the text and the line always agree.
        var first = period.Values(series.Stored.Observations, today)[0];
        if (first.Date != latest.Date && first.Date != previous?.Date)
            yield return Since(first);

        string Since(Observation from) =>
            $"{Format.Change(definition, from.Value, latest.Value)} since {Format.Period(definition, from.Date)}";
    }
}
