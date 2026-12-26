using System.Globalization;

namespace FinanceDashboard.Sources;

/// <summary>Reads series from the ECB Data Portal, which is free and needs no key.</summary>
public sealed class EcbSeriesSource(HttpClient http, TimeProvider time) : ISeriesSource
{
    private const int YearsOfHistory = 10;

    public SeriesSource Kind => SeriesSource.Ecb;

    public async Task<FetchedSeries> FetchAsync(string sourceKey, CancellationToken cancellationToken)
    {
        // One month more than the longest chart, so that the chart starts at its left edge.
        var from = time.GetUtcNow().AddYears(-YearsOfHistory).AddMonths(-1);
        var url = $"https://data-api.ecb.europa.eu/service/data/{sourceKey}" +
                  $"?format=csvdata&detail=dataonly&startPeriod={from:yyyy-MM-dd}";

        var observations = Parse(await http.GetStringAsync(url, cancellationToken));
        return new FetchedSeries(sourceKey.StartsWith("EXR/", StringComparison.Ordinal) ? "USD" : "%", observations);
    }

    public static IReadOnlyList<Observation> Parse(string csv)
    {
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var header = lines.Length > 0 ? lines[0].Split(',') : [];
        var dateColumn = Array.IndexOf(header, "TIME_PERIOD");
        var valueColumn = Array.IndexOf(header, "OBS_VALUE");
        if (dateColumn < 0 || valueColumn < 0)
            throw new FormatException("The ECB answer has no TIME_PERIOD and OBS_VALUE columns.");

        var observations = new List<Observation>();
        foreach (var line in lines.Skip(1))
        {
            // Only the free-text columns, which come later, can hold quoted commas.
            var cells = line.Split(',');
            var value = cells[valueColumn];
            if (value is "" or "NaN")
                continue; // The ECB publishes no value for this period.

            observations.Add(new Observation(
                ParsePeriod(cells[dateColumn]),
                decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture)));
        }

        if (observations.Count == 0)
            throw new FormatException("The ECB answer has no values.");
        return [.. observations.OrderBy(o => o.Date)];
    }

    private static DateOnly ParsePeriod(string period) =>
        DateOnly.ParseExact(period.Length == 7 ? period + "-01" : period, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
