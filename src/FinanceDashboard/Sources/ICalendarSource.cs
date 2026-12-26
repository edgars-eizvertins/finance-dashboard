namespace FinanceDashboard.Sources;

public readonly record struct CalendarEvent(DateOnly Date, string Title);

/// <summary>Reads coming dates from an official page. Throws when it finds none.</summary>
public interface ICalendarSource
{
    string Id { get; }
    string Name { get; }
    string PageUrl { get; }

    Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateOnly today, CancellationToken cancellationToken);
}
