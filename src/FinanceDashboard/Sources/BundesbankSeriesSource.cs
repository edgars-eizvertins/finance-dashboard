using System.Globalization;
using System.Text.RegularExpressions;

namespace FinanceDashboard.Sources;

/// <summary>
/// Reads daily Euribor from the Bundesbank's free API. A day's rate appears there on the next
/// working day, usually at about 10:00 in Frankfurt. Commercial use needs a licence from EMMI.
/// </summary>
public sealed partial class BundesbankSeriesSource(HttpClient http, TimeProvider time) : ISeriesSource
{
    public SeriesSource Kind => SeriesSource.Bundesbank;

    public async Task<FetchedSeries> FetchAsync(string sourceKey, CancellationToken cancellationToken)
    {
        var url = $"https://api.statistiken.bundesbank.de/rest/data/{sourceKey}" +
                  $"?format=csv&lang=de&startPeriod={History.Start(time):yyyy-MM-dd}";
        return new FetchedSeries("%", Parse(await http.GetStringAsync(url, cancellationToken)));
    }

    public static IReadOnlyList<Observation> Parse(string csv)
    {
        // A German CSV file: descriptive lines first, then "2026-12-22;2,939;" for each day.
        var observations = Row().Matches(csv)
            .Where(row => row.Groups["value"].Value != ".") // No value on this day, such as a weekend.
            .Select(row => new Observation(
                DateOnly.ParseExact(row.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                decimal.Parse(row.Groups["value"].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture)))
            .OrderBy(o => o.Date)
            .ToList();

        return observations.Count > 0 ? observations : throw new FormatException("The Bundesbank answer has no values.");
    }

    [GeneratedRegex(@"^(?<date>\d{4}-\d\d-\d\d);(?<value>[^;\r\n]+)", RegexOptions.Multiline)]
    private static partial Regex Row();
}
