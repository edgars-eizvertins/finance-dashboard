using System.Text.Json;

namespace FinanceDashboard.Sources;

/// <summary>
/// Reads daily closing prices from Yahoo's chart endpoint. It is unofficial and can change or
/// disappear, so nothing outside this class knows about it.
/// </summary>
public sealed class YahooSeriesSource(HttpClient http, TimeProvider time) : ISeriesSource
{
    public SeriesSource Kind => SeriesSource.Yahoo;

    public async Task<FetchedSeries> FetchAsync(string sourceKey, CancellationToken cancellationToken)
    {
        // The full history every time costs one request, the same as a few days would, and it
        // also corrects stored prices after a share split.
        var url = "https://query1.finance.yahoo.com/v8/finance/chart/" +
                  $"{Uri.EscapeDataString(sourceKey)}?range=10y&interval=1d";
        return Parse(await http.GetStringAsync(url, cancellationToken), sourceKey, time.GetUtcNow());
    }

    public static FetchedSeries Parse(string json, string symbol, DateTimeOffset now)
    {
        using var document = JsonDocument.Parse(json);
        var chart = document.RootElement.GetProperty("chart");
        if (chart.GetProperty("result") is not { ValueKind: JsonValueKind.Array } results || results.GetArrayLength() == 0)
            throw new FormatException($"Yahoo has no data for {symbol}.");

        var result = results[0];
        var meta = result.GetProperty("meta");
        if (meta.GetProperty("symbol").GetString() != symbol)
            throw new FormatException($"Yahoo answered with another symbol than {symbol}.");
        if (meta.GetProperty("dataGranularity").GetString() != "1d")
            throw new FormatException($"Yahoo did not answer with daily prices for {symbol}.");

        // Timestamps are resolved with the exchange's own time zone rules. The "gmtoffset" field
        // is only today's offset and would move half the year's closes to the wrong day.
        var zone = TimeZoneInfo.FindSystemTimeZoneById(meta.GetProperty("exchangeTimezoneName").GetString()!);
        DateOnly ExchangeDate(long seconds) =>
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(seconds), zone).DateTime);

        var session = meta.GetProperty("currentTradingPeriod").GetProperty("regular");
        var sessionDate = ExchangeDate(session.GetProperty("start").GetInt64());
        var sessionIsOver = now.ToUnixTimeSeconds() >= session.GetProperty("end").GetInt64();

        // Only the daily closes are used, never "regularMarketPrice". For a futures symbol that
        // field can already show the next contract while the closes still follow the old one.
        var closes = result.GetProperty("indicators").GetProperty("quote")[0].GetProperty("close");
        var observations = new List<Observation>();
        foreach (var (timestamp, close) in result.GetProperty("timestamp").EnumerateArray().Zip(closes.EnumerateArray()))
        {
            if (close.ValueKind == JsonValueKind.Null)
                continue; // Yahoo has no price for this day.

            var date = ExchangeDate(timestamp.GetInt64());
            if (date > sessionDate || (date == sessionDate && !sessionIsOver))
                continue; // Still trading, so this is not a close yet.

            observations.Add(new Observation(date, Math.Round(close.GetDecimal(), 4)));
        }

        if (observations.Count == 0)
            throw new FormatException($"Yahoo has no closing prices for {symbol}.");
        return new FetchedSeries(meta.GetProperty("currency").GetString()!, [.. observations.OrderBy(o => o.Date)]);
    }
}
