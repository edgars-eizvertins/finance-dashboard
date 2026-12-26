using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace FinanceDashboard.Sources;

public sealed partial class EcbCalendarSource(HttpClient http) : ICalendarSource
{
    public string Id => "calendar-ecb";
    public string Name => "ECB";
    public string PageUrl => "https://www.ecb.europa.eu/press/calendars/mgcgc/html/index.en.html";

    public async Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateOnly today, CancellationToken cancellationToken) =>
        Parse(await http.GetStringAsync(PageUrl, cancellationToken), today);

    public static IReadOnlyList<CalendarEvent> Parse(string html, DateOnly today)
    {
        // The decision comes on the day with the press conference. The "(Day 1)" and "(Day 2)"
        // labels are not reliable: the page leaves them out for some meetings.
        var events = Entry().Matches(html)
            .Select(m => (Date: m.Groups["date"].Value, Text: WebUtility.HtmlDecode(m.Groups["text"].Value)))
            .Where(e => e.Text.Contains("press conference", StringComparison.OrdinalIgnoreCase)
                     && e.Text.Contains("monetary policy meeting", StringComparison.OrdinalIgnoreCase)
                     && !e.Text.Contains("non-monetary", StringComparison.OrdinalIgnoreCase))
            .Select(e => new CalendarEvent(
                DateOnly.ParseExact(e.Date, "dd/MM/yyyy", CultureInfo.InvariantCulture), "ECB interest rate decision"))
            .Where(e => e.Date >= today)
            .OrderBy(e => e.Date)
            .ToList();

        return events.Count > 0 ? events : throw new FormatException("Found no coming rate decisions on the ECB page.");
    }

    [GeneratedRegex(@"<dt>\s*(?<date>\d\d/\d\d/\d{4})\s*</dt>\s*<dd>(?<text>.*?)</dd>", RegexOptions.Singleline)]
    private static partial Regex Entry();
}
