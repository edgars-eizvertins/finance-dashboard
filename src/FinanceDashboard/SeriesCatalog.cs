using Microsoft.Extensions.Options;

namespace FinanceDashboard;

public enum ValueKind { Percent, ExchangeRate, Price }

public enum SeriesSource { Ecb, Bundesbank, Yahoo }

/// <param name="Decimals">How many decimals the page shows.</param>
/// <param name="SourceKey">What the source calls the series: a series key or a ticker symbol.</param>
/// <param name="IsMonthly">The date is the first day of the month that the value covers.</param>
/// <param name="MaxAgeDays">Days after the end of the covered period before the value counts as old.</param>
/// <param name="IsReadOften">Read every few hours instead of once a day, because it is published during the day.</param>
public sealed record SeriesDefinition(
    string Id,
    string Name,
    ValueKind Kind,
    int Decimals,
    SeriesSource Source,
    string SourceKey,
    bool IsMonthly,
    int MaxAgeDays,
    bool IsReadOften = false)
{
    public string SourceName => Source switch
    {
        SeriesSource.Ecb => "ECB Data Portal",
        SeriesSource.Bundesbank => "Deutsche Bundesbank",
        _ => "Yahoo Finance (unofficial)",
    };

    public string SourceUrl => Source switch
    {
        SeriesSource.Ecb => $"https://data.ecb.europa.eu/data/datasets/{SourceKey.Split('/')[0]}/{SourceKey.Replace('/', '.')}",
        SeriesSource.Bundesbank => $"https://statistiken.bundesbank.de/statistiken-en/timeseries/{SourceKey}",
        _ => $"https://finance.yahoo.com/quote/{Uri.EscapeDataString(SourceKey)}",
    };
}

/// <summary>Everything the dashboard tracks: the fixed series plus the configured watchlist.</summary>
public sealed class SeriesCatalog
{
    // A month's Euribor average appears early in the next month, so just before that the newest
    // one is a full month old. Daily series pause for weekends and for holidays such as Easter.
    private const int MonthlyMaxAge = 45;
    private const int DailyMaxAge = 7;

    // The final January figure comes in late February, so December's can be 56 days old by then.
    private const int InflationMaxAge = 60;

    public static readonly IReadOnlyList<SeriesDefinition> EuriborDaily =
        [DailyEuribor("3 months", "3m", "M03"), DailyEuribor("6 months", "6m", "M06"), DailyEuribor("12 months", "12m", "M12")];

    public static readonly IReadOnlyList<SeriesDefinition> EuriborMonthly =
        [MonthlyEuribor("3 months", "3m", "EURIBOR3MD_"), MonthlyEuribor("6 months", "6m", "EURIBOR6MD_"), MonthlyEuribor("12 months", "12m", "EURIBOR1YD_")];

    public static readonly IReadOnlyList<SeriesDefinition> Inflation =
        [YearlyInflation("Euro area", "euro-area", "U2"), YearlyInflation("Latvia", "latvia", "LV")];

    public static readonly SeriesDefinition DepositRate = new(
        "ecb-deposit-rate", "ECB deposit rate", ValueKind.Percent, Decimals: 2, SeriesSource.Ecb,
        "FM/D.U2.EUR.4F.KR.DFR.LEV", IsMonthly: false, DailyMaxAge);

    public static readonly SeriesDefinition EurUsd = new(
        "eur-usd", "EUR/USD", ValueKind.ExchangeRate, Decimals: 4, SeriesSource.Ecb,
        "EXR/D.USD.EUR.SP00.A", IsMonthly: false, DailyMaxAge, IsReadOften: true);

    public static readonly SeriesDefinition Brent = new(
        "brent", "Brent oil", ValueKind.Price, Decimals: 2, SeriesSource.Yahoo,
        "BZ=F", IsMonthly: false, DailyMaxAge);

    public SeriesCatalog(IOptions<WatchlistOptions> watchlist)
    {
        Watchlist = [.. watchlist.Value.Items.Select(item => new SeriesDefinition(
            $"watch-{item.Symbol.Trim().ToUpperInvariant()}",
            string.IsNullOrWhiteSpace(item.Name) ? item.Symbol : item.Name,
            ValueKind.Price, Decimals: 2, SeriesSource.Yahoo, item.Symbol.Trim().ToUpperInvariant(),
            IsMonthly: false, DailyMaxAge))];

        if (Watchlist.Any(s => s.SourceKey.Length == 0))
            throw new InvalidOperationException("watchlist.json has an item without a Symbol.");
        if (Watchlist.DistinctBy(s => s.Id).Count() != Watchlist.Count)
            throw new InvalidOperationException("watchlist.json lists the same Symbol twice.");

        All = [.. EuriborDaily, .. EuriborMonthly, .. Inflation, DepositRate, EurUsd, Brent, .. Watchlist];
    }

    public IReadOnlyList<SeriesDefinition> Watchlist { get; }
    public IReadOnlyList<SeriesDefinition> All { get; }

    private static SeriesDefinition DailyEuribor(string name, string id, string key) => new(
        $"euribor-daily-{id}", name, ValueKind.Percent, Decimals: 3, SeriesSource.Bundesbank,
        $"BBIG1/D.D0.EUR.MMKT.EURIBOR.{key}.BID._Z", IsMonthly: false, DailyMaxAge, IsReadOften: true);

    private static SeriesDefinition MonthlyEuribor(string name, string id, string key) => new(
        $"euribor-{id}", name, ValueKind.Percent, Decimals: 3, SeriesSource.Ecb,
        $"FM/M.U2.EUR.RT.MM.{key}.HSTA", IsMonthly: true, MonthlyMaxAge);

    // The older ICP dataset still answers, but it ends in December 2025.
    private static SeriesDefinition YearlyInflation(string name, string id, string area) => new(
        $"inflation-{id}", name, ValueKind.Percent, Decimals: 1, SeriesSource.Ecb,
        $"HICP/M.{area}.N.000000.4D0.ANR", IsMonthly: true, InflationMaxAge);
}
