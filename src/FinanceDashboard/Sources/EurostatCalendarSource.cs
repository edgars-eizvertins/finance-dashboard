using System.Globalization;
using System.Text.Json;

namespace FinanceDashboard.Sources;

/// <summary>Reads euro area inflation dates from the data behind Eurostat's release calendar page.</summary>
public sealed class EurostatCalendarSource(HttpClient http) : ICalendarSource
{
    private const int DaysAhead = 365;

    public string Id => "calendar-eurostat";
    public string Name => "Eurostat";
    public string PageUrl => "https://ec.europa.eu/eurostat/news/release-calendar";

    public async Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var url = "https://ec.europa.eu/eurostat/o/calendars/eventsJson?type=releaseCalendar&timeZone=Europe/Brussels" +
                  $"&start={today:yyyy-MM-dd}T00:00:00Z&end={today.AddDays(DaysAhead):yyyy-MM-dd}T00:00:00Z";
        return Parse(await http.GetStringAsync(url, cancellationToken), today);
    }

    public static IReadOnlyList<CalendarEvent> Parse(string json, DateOnly today)
    {
        using var document = JsonDocument.Parse(json);
        var events = new List<CalendarEvent>();
        foreach (var release in document.RootElement.EnumerateArray())
        {
            var label = release.GetProperty("title").GetString() switch
            {
                "Flash estimate inflation euro area" => "Euro area inflation, first estimate",
                "Inflation (HICP)" => "Euro area inflation, final",
                _ => null,
            };
            if (label is null)
                continue;

            // Only the day is used: the time in this field is the same for every release.
            var date = DateOnly.ParseExact(release.GetProperty("start").GetString()![..10], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (date >= today)
                events.Add(new CalendarEvent(date, $"{label} ({release.GetProperty("period").GetString()})"));
        }

        return events.Count > 0
            ? [.. events.OrderBy(e => e.Date)]
            : throw new FormatException("Found no coming inflation releases in the Eurostat calendar.");
    }
}
