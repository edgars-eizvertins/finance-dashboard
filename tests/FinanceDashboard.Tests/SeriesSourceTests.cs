using FinanceDashboard.Sources;

namespace FinanceDashboard.Tests;

public class SeriesSourceTests
{
    private static DateOnly Day(int month, int day) => new(2026, month, day);

    [Fact]
    public void Ecb_monthly_average_is_dated_to_the_first_of_its_month()
    {
        var observations = EcbSeriesSource.Parse(Sample.Read("ecb-euribor-3m.csv"));

        Assert.Equal(6, observations.Count);
        Assert.Equal(new Observation(Day(11, 1), 2.7874762m), observations[^1]);
        Assert.Equal(new Observation(Day(6, 1), 2.339m), observations[0]);
    }

    [Fact]
    public void Ecb_daily_series_is_read()
    {
        Assert.Equal(new Observation(Day(12, 24), 1.0695m), EcbSeriesSource.Parse(Sample.Read("ecb-eurusd.csv"))[^1]);

        var rate = EcbSeriesSource.Parse(Sample.Read("ecb-deposit-rate.csv"));
        Assert.Equal(2.5m, rate.Single(o => o.Date == Day(12, 22)).Value);
        Assert.Equal(2.75m, rate.Single(o => o.Date == Day(12, 23)).Value);
    }

    [Fact]
    public void Ecb_period_without_a_value_is_left_out()
    {
        var observations = EcbSeriesSource.Parse("KEY,TIME_PERIOD,OBS_VALUE\nX,2026-12-23,1.5\nX,2026-12-24,\nX,2026-12-25,NaN\n");

        Assert.Equal([new Observation(Day(12, 23), 1.5m)], observations);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Service unavailable</html>")]
    [InlineData("KEY,TIME_PERIOD,OBS_VALUE\n")]
    public void Ecb_answer_without_values_is_an_error(string answer) =>
        Assert.Throws<FormatException>(() => EcbSeriesSource.Parse(answer));

    [Fact]
    public void Bundesbank_daily_rates_are_read_without_the_weekend()
    {
        var observations = BundesbankSeriesSource.Parse(Sample.Read("bundesbank-euribor-3m.csv"));

        Assert.Equal(
            [
                new(Day(12, 15), 2.941m), new(Day(12, 16), 2.951m), new(Day(12, 17), 2.932m),
                new(Day(12, 18), 2.931m), new(Day(12, 21), 2.915m), new(Day(12, 22), 2.939m),
            ],
            observations);
    }

    [Fact]
    public void Bundesbank_negative_rate_is_read_and_an_answer_without_values_is_an_error()
    {
        Assert.Equal([new Observation(new(2016, 12, 1), -0.313m)], BundesbankSeriesSource.Parse("x;y;\r\n2016-12-01;-0,313;\r\n"));
        Assert.Throws<FormatException>(() => BundesbankSeriesSource.Parse("2026-12-20;.;Kein Wert vorhanden\n"));
        Assert.Throws<FormatException>(() => BundesbankSeriesSource.Parse("<html></html>"));
    }

    [Fact]
    public void Yahoo_days_without_a_price_are_left_out()
    {
        var series = YahooSeriesSource.Parse(Sample.Read("yahoo-vwce.json"), "VWCE.DE", Sample.SavedAt);

        // Yahoo sent null for 18 and 21 December.
        Assert.Equal("EUR", series.Unit);
        Assert.Equal(
            [new(Day(12, 17), 166.46m), new(Day(12, 22), 169.22m), new(Day(12, 23), 170.36m)],
            series.Observations);
    }

    [Fact]
    public void Yahoo_header_price_of_the_next_futures_contract_is_not_used()
    {
        var series = YahooSeriesSource.Parse(Sample.Read("yahoo-brent.json"), "BZ=F", Sample.SavedAt);

        // The header says 88.22, which is the March contract. The closes are for February.
        Assert.Equal(new Observation(Day(12, 24), 90.8m), series.Observations[^1]);
        Assert.DoesNotContain(series.Observations, o => o.Value == 88.22m);
    }

    [Fact]
    public void Yahoo_price_of_a_running_session_is_not_a_close()
    {
        var duringTheSession = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

        var series = YahooSeriesSource.Parse(Sample.Read("yahoo-vwce.json"), "VWCE.DE", duringTheSession);

        Assert.Equal(Day(12, 22), series.Observations[^1].Date);
    }

    [Fact]
    public void Yahoo_summer_close_keeps_its_day_when_read_in_winter()
    {
        // Midnight on 1 July in New York, read while New York is one hour further from UTC.
        const string json = """
            {"chart":{"result":[{"meta":{"currency":"USD","symbol":"BZ=F","dataGranularity":"1d","gmtoffset":-18000,
              "exchangeTimezoneName":"America/New_York","currentTradingPeriod":{"regular":{"start":1798122600,"end":1798135200}}},
              "timestamp":[1782878400],"indicators":{"quote":[{"close":[80.5]}]}}],"error":null}}
            """;

        var series = YahooSeriesSource.Parse(json, "BZ=F", Sample.SavedAt);

        Assert.Equal([new Observation(Day(7, 1), 80.5m)], series.Observations);
    }

    [Fact]
    public void Yahoo_unknown_or_different_symbol_is_an_error()
    {
        Assert.Throws<FormatException>(() =>
            YahooSeriesSource.Parse(Sample.Read("yahoo-unknown-symbol.json"), "NOSUCH123.XX", Sample.SavedAt));
        Assert.Throws<FormatException>(() =>
            YahooSeriesSource.Parse(Sample.Read("yahoo-vwce.json"), "EUNL.DE", Sample.SavedAt));
    }
}
