using FinanceDashboard.Sources;
using FinanceDashboard.Storage;

namespace FinanceDashboard.Dashboard;

public sealed record SeriesSnapshot(SeriesDefinition Definition, StoredSeries Stored, SourceStatus? Status, string? StaleReason)
{
    public Observation? Latest => Stored.Observations.Count > 0 ? Stored.Observations[^1] : null;

    public Observation? Previous => Stored.Observations.Count > 1 ? Stored.Observations[^2] : null;
}

/// <summary>
/// "What changed this week" as plain rules over the stored data. It states what moved and by how
/// much. It does not guess why, and it leaves stale data out instead of comparing with it.
/// </summary>
public static class WeeklySummary
{
    private const int Days = 7;
    private const int EventDaysAhead = 14;
    private const decimal LittleChangedPercent = 0.5m;

    public static IReadOnlyList<string> Build(
        IReadOnlyList<SeriesSnapshot> series, IReadOnlyList<StoredEvent> events, DateOnly today, DateTimeOffset now)
    {
        var fresh = series.Where(s => s.StaleReason is null && s.Latest is not null).ToList();
        List<string> lines =
        [
            .. fresh.Where(s => s.Definition == SeriesCatalog.DepositRate).Select(s => DepositRate(s, today)),
            .. DailyEuribor([.. fresh.Where(s => SeriesCatalog.EuriborDaily.Contains(s.Definition))]),
            .. NewMonthly("Euribor averages", [.. fresh.Where(s => SeriesCatalog.EuriborMonthly.Contains(s.Definition))], now),
            .. NewMonthly("inflation figures", [.. fresh.Where(s => SeriesCatalog.Inflation.Contains(s.Definition))], now),
            .. Moves([.. fresh.Where(s => s.Definition.Kind != ValueKind.Percent)]),
        ];

        var stale = series.Where(s => s.StaleReason is not null and not Freshness.NotLoaded).Select(s => FullName(s.Definition)).ToList();
        if (stale.Count > 0)
            lines.Add($"Not compared, because the data is missing or old: {string.Join(", ", stale)}.");

        var coming = events.Where(e => e.Date >= today && e.Date.DayNumber - today.DayNumber <= EventDaysAhead)
            .Select(e => $"{e.Title}, {Format.Date(e.Date)}").ToList();
        if (coming.Count > 0)
            lines.Add($"In the next two weeks: {string.Join("; ", coming)}.");
        return lines;
    }

    public static string FullName(SeriesDefinition definition) =>
        SeriesCatalog.EuriborMonthly.Contains(definition) ? $"Euribor {definition.Name}, monthly average"
        : SeriesCatalog.EuriborDaily.Contains(definition) ? $"Euribor {definition.Name}"
        : SeriesCatalog.Inflation.Contains(definition) ? $"Inflation, {definition.Name}"
        : definition.Name;

    /// <summary>The last value at least a week before the newest one, unless a gap makes it much older.</summary>
    public static Observation? WeekBefore(IReadOnlyList<Observation> observations) =>
        observations.Count == 0 ? null : LastUntil(observations, observations[^1].Date.AddDays(-Days));

    /// <summary>The value on the target day or up to a week before it.</summary>
    public static Observation? LastUntil(IReadOnlyList<Observation> observations, DateOnly target)
    {
        var index = observations.Count - 1;
        while (index >= 0 && observations[index].Date > target)
            index--;
        return index >= 0 && target.DayNumber - observations[index].Date.DayNumber <= Days ? observations[index] : null;
    }

    /// <summary>The first day of the current value, or null if it has not changed in the stored data.</summary>
    public static (DateOnly Date, decimal Before)? LastChange(IReadOnlyList<Observation> observations)
    {
        for (var i = observations.Count - 1; i > 0; i--)
        {
            if (observations[i].Value != observations[i - 1].Value)
                return (observations[i].Date, observations[i - 1].Value);
        }

        return null;
    }

    private static string DepositRate(SeriesSnapshot s, DateOnly today)
    {
        var latest = s.Latest!.Value;
        var value = Format.Value(s.Definition, latest.Value, s.Stored.Unit);
        return LastChange(s.Stored.Observations) is { } change && today.DayNumber - change.Date.DayNumber <= Days
            ? $"The ECB deposit rate went {(latest.Value > change.Before ? "up" : "down")} from " +
              $"{Format.Value(s.Definition, change.Before, s.Stored.Unit)} to {value} on {Format.Date(change.Date)}."
            : $"The ECB deposit rate did not change. It is {value}.";
    }

    private static IEnumerable<string> DailyEuribor(IReadOnlyList<SeriesSnapshot> series)
    {
        var moves = series.Where(s => WeekBefore(s.Stored.Observations) is not null)
            .GroupBy(s => (From: WeekBefore(s.Stored.Observations)!.Value.Date, To: s.Latest!.Value.Date));
        foreach (var period in moves)
        {
            var values = period.Select(s => ValueAndChange(s, WeekBefore(s.Stored.Observations)!.Value));
            yield return $"Euribor ({Format.ShortDate(period.Key.From)} to {Format.ShortDate(period.Key.To)}): {string.Join(", ", values)}.";
        }
    }

    private static IEnumerable<string> NewMonthly(string title, IReadOnlyList<SeriesSnapshot> series, DateTimeOffset now) => series
        .Where(s => s.Previous is not null && now - s.Stored.NewestWasAdded <= TimeSpan.FromDays(Days))
        .GroupBy(s => Format.Period(s.Definition, s.Latest!.Value.Date))
        .Select(month => $"New {title} for {month.Key}: " +
                         $"{string.Join(", ", month.Select(s => ValueAndChange(s, s.Previous!.Value)))}.");

    private static string ValueAndChange(SeriesSnapshot s, Observation from) =>
        $"{s.Definition.Name} {Format.Value(s.Definition, s.Latest!.Value.Value, s.Stored.Unit)} " +
        $"({Format.Change(s.Definition, from.Value, s.Latest!.Value.Value)})";

    private static IEnumerable<string> Moves(IReadOnlyList<SeriesSnapshot> series)
    {
        var moves = series.Select(s => (Series: s, From: WeekBefore(s.Stored.Observations)))
            .Where(m => m.From is { Value: not 0 })
            .Select(m => (m.Series, From: m.From!.Value, To: m.Series.Latest!.Value,
                Percent: (m.Series.Latest!.Value.Value / m.From!.Value.Value - 1) * 100))
            .OrderByDescending(m => Math.Abs(m.Percent))
            .ToList();

        foreach (var (s, from, to, percent) in moves.Where(m => Math.Abs(m.Percent) >= LittleChangedPercent))
        {
            var meaning = s.Definition != SeriesCatalog.EurUsd ? ""
                : percent > 0 ? " One euro buys more dollars." : " One euro buys fewer dollars.";
            yield return $"{FullName(s.Definition)} {(percent > 0 ? "rose" : "fell")} {Math.Abs(percent):0.0}% to " +
                         $"{Format.Value(s.Definition, to.Value, s.Stored.Unit)} ({Format.ShortDate(from.Date)} to {Format.ShortDate(to.Date)}).{meaning}";
        }

        var flat = moves.Where(m => Math.Abs(m.Percent) < LittleChangedPercent)
            .Select(m => $"{FullName(m.Series.Definition)} ({Format.Change(m.Series.Definition, m.From.Value, m.To.Value)})").ToList();
        if (flat.Count > 0)
            yield return $"Little changed over the week: {string.Join(", ", flat)}.";
    }
}
