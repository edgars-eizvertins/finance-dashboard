using Microsoft.Extensions.Options;

namespace FinanceDashboard;

public enum ValueKind { Percent, ExchangeRate, Price }

public enum SeriesSource { Ecb, Yahoo }

/// <param name="SourceKey">What the source calls the series: an ECB series key or a ticker symbol.</param>
/// <param name="IsMonthly">The date is the first day of the month that the value covers.</param>
/// <param name="MaxAgeDays">Days after the end of the covered period before the value counts as old.</param>
public sealed record SeriesDefinition(
    string Id,
    string Name,
    ValueKind Kind,
    SeriesSource Source,
    string SourceKey,
    bool IsMonthly,
    int MaxAgeDays)
{
    public string SourceName => Source == SeriesSource.Ecb ? "ECB Data Portal" : "Yahoo Finance (unofficial)";

    public string SourceUrl => Source == SeriesSource.Ecb
        ? $"https://data.ecb.europa.eu/data/datasets/{SourceKey.Split('/')[0]}/{SourceKey.Replace('/', '.')}"
        : $"https://finance.yahoo.com/quote/{Uri.EscapeDataString(SourceKey)}";
}

/// <summary>Everything the dashboard tracks: the fixed series plus the configured watchlist.</summary>
public sealed class SeriesCatalog
{
    // A month's Euribor average appears early in the next month, so just before that the newest
    // one is a full month old. Daily series pause for weekends and for holidays such as Easter.
    private const int MonthlyMaxAge = 45;
    private const int DailyMaxAge = 7;

    public static readonly SeriesDefinition Euribor3M = Euribor("3 months", "3m", "EURIBOR3MD_");
    public static readonly SeriesDefinition Euribor6M = Euribor("6 months", "6m", "EURIBOR6MD_");
    public static readonly SeriesDefinition Euribor12M = Euribor("12 months", "12m", "EURIBOR1YD_");

    public static readonly SeriesDefinition DepositRate = new(
        "ecb-deposit-rate", "ECB deposit rate", ValueKind.Percent, SeriesSource.Ecb,
        "FM/D.U2.EUR.4F.KR.DFR.LEV", IsMonthly: false, DailyMaxAge);

    public static readonly SeriesDefinition EurUsd = new(
        "eur-usd", "EUR/USD", ValueKind.ExchangeRate, SeriesSource.Ecb,
        "EXR/D.USD.EUR.SP00.A", IsMonthly: false, DailyMaxAge);

    public static readonly SeriesDefinition Brent = new(
        "brent", "Brent oil", ValueKind.Price, SeriesSource.Yahoo,
        "BZ=F", IsMonthly: false, DailyMaxAge);

    public SeriesCatalog(IOptions<WatchlistOptions> watchlist)
    {
        Watchlist = [.. watchlist.Value.Items.Select(item => new SeriesDefinition(
            $"watch-{item.Symbol.Trim().ToUpperInvariant()}",
            string.IsNullOrWhiteSpace(item.Name) ? item.Symbol : item.Name,
            ValueKind.Price, SeriesSource.Yahoo, item.Symbol.Trim().ToUpperInvariant(),
            IsMonthly: false, DailyMaxAge))];

        if (Watchlist.Any(s => s.SourceKey.Length == 0))
            throw new InvalidOperationException("watchlist.json has an item without a Symbol.");
        if (Watchlist.DistinctBy(s => s.Id).Count() != Watchlist.Count)
            throw new InvalidOperationException("watchlist.json lists the same Symbol twice.");

        WatchlistIsPlaceholder = watchlist.Value.Placeholder;
        All = [Euribor3M, Euribor6M, Euribor12M, DepositRate, EurUsd, Brent, .. Watchlist];
    }

    public IReadOnlyList<SeriesDefinition> Watchlist { get; }
    public bool WatchlistIsPlaceholder { get; }
    public IReadOnlyList<SeriesDefinition> All { get; }

    private static SeriesDefinition Euribor(string name, string id, string key) => new(
        $"euribor-{id}", name, ValueKind.Percent, SeriesSource.Ecb,
        $"FM/M.U2.EUR.RT.MM.{key}.HSTA", IsMonthly: true, MonthlyMaxAge);
}
