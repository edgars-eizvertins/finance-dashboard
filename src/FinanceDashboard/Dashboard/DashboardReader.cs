using FinanceDashboard.Sources;
using FinanceDashboard.Storage;

namespace FinanceDashboard.Dashboard;

public sealed record CalendarSnapshot(ICalendarSource Source, SourceStatus? Status, string? StaleReason);

public sealed record DashboardSnapshot(
    DateOnly Today,
    IReadOnlyDictionary<string, SeriesSnapshot> Series,
    IReadOnlyList<StoredEvent> Events,
    IReadOnlyList<CalendarSnapshot> Calendars,
    IReadOnlyList<string> WeeklySummary)
{
    public SeriesSnapshot this[SeriesDefinition definition] => Series[definition.Id];

    /// <summary>True until every source has been tried once, which takes about a minute on the first start.</summary>
    public bool IsLoading => Series.Values.Any(s => s.Status is null) || Calendars.Any(c => c.Status is null);
}

/// <summary>Reads everything the page shows from the database. It never calls a source.</summary>
public sealed class DashboardReader(
    SeriesCatalog catalog, IEnumerable<ICalendarSource> calendars, DashboardStore store, LocalClock clock)
{
    public DashboardSnapshot Read()
    {
        var today = clock.Today;
        var series = catalog.All.Select(definition =>
        {
            var stored = store.GetSeries(definition.Id);
            var status = store.GetStatus(definition.Id);
            return new SeriesSnapshot(definition, stored, status, Freshness.StaleReason(definition, stored, status, clock));
        }).ToList();
        var events = store.GetEvents(today);

        return new DashboardSnapshot(
            today,
            series.ToDictionary(s => s.Definition.Id),
            events,
            [.. calendars.Select(c =>
            {
                var status = store.GetStatus(c.Id);
                return new CalendarSnapshot(c, status, Freshness.StaleReason(status, clock));
            })],
            WeeklySummary.Build(series, events, today, clock.Now));
    }
}
