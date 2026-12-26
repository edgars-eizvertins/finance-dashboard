using System.Globalization;
using System.Text.RegularExpressions;

namespace FinanceDashboard.Sources;

public sealed partial class FedCalendarSource(HttpClient http) : ICalendarSource
{
    public string Id => "calendar-fed";
    public string Name => "Federal Reserve";
    public string PageUrl => "https://www.federalreserve.gov/monetarypolicy/fomccalendars.htm";

    public async Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateOnly today, CancellationToken cancellationToken) =>
        Parse(await http.GetStringAsync(PageUrl, cancellationToken), today);

    public static IReadOnlyList<CalendarEvent> Parse(string html, DateOnly today)
    {
        var events = new List<CalendarEvent>();
        var years = YearHeading().Matches(html);
        for (var y = 0; y < years.Count; y++)
        {
            var year = int.Parse(years[y].Groups["year"].Value, CultureInfo.InvariantCulture);
            if (year < today.Year)
                continue;

            var section = html[years[y].Index..(y + 1 < years.Count ? years[y + 1].Index : html.Length)];
            var meetings = Meeting().Matches(section);
            for (var m = 0; m < meetings.Count; m++)
            {
                var block = section[meetings[m].Index..(m + 1 < meetings.Count ? meetings[m + 1].Index : section.Length)];
                var days = meetings[m].Groups["days"].Value.Trim();

                // Neither brings a scheduled rate decision. The October 2027 strategy meeting is the
                // first of its kind: https://www.federalreserve.gov/newsevents/pressreleases/monetary20261112a.htm
                if (block.Contains("Strategy Meeting", StringComparison.OrdinalIgnoreCase) || days.Contains('('))
                    continue;

                events.Add(new CalendarEvent(
                    DecisionDate(year, meetings[m].Groups["month"].Value.Trim(), days), "Fed interest rate decision"));
            }
        }

        events = [.. events.Where(e => e.Date >= today).OrderBy(e => e.Date)];
        return events.Count > 0 ? events : throw new FormatException("Found no coming rate decisions on the Fed page.");
    }

    /// <summary>The decision comes on the last day: "January", "26-27" or "Apr/May", "30-1".</summary>
    private static DateOnly DecisionDate(int year, string months, string days)
    {
        var range = DayRange().Match(days);
        if (!range.Success)
            throw new FormatException($"Cannot read the Fed meeting date \"{months} {days}\".");

        var lastMonth = months.Split('/')[^1];
        return DateOnly.ParseExact(
            $"{year} {lastMonth[..3]} {range.Groups["last"].Value}", "yyyy MMM d", CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"(?<year>\d{4}) FOMC Meetings")]
    private static partial Regex YearHeading();

    [GeneratedRegex(@"fomc-meeting__month[^>]*>\s*<strong>(?<month>[^<]+)</strong>.*?fomc-meeting__date[^>]*>(?<days>[^<]+)<",
        RegexOptions.Singleline)]
    private static partial Regex Meeting();

    [GeneratedRegex(@"^(\d{1,2}-)?(?<last>\d{1,2})\*?$")]
    private static partial Regex DayRange();
}
