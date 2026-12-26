using FinanceDashboard.Dashboard;
using FinanceDashboard.Sources;
using FinanceDashboard.Storage;

namespace FinanceDashboard.Tests;

public class DashboardTests
{
    private static readonly DateOnly Today = Sample.SavedOn;
    private static readonly DateTimeOffset Now = Sample.SavedAt;
    private static readonly SourceStatus Ok = new(Now, Now, null);

    [Fact]
    public void Value_older_than_expected_is_stale_even_when_the_source_answers()
    {
        var clock = new TestTime(Now).Clock();
        string? Reason(SeriesDefinition series, DateOnly newest) =>
            Freshness.StaleReason(series, new StoredSeries("", [new(newest, 1m)], null), Ok, clock);

        Assert.Null(Reason(SeriesCatalog.Brent, Today.AddDays(-7)));
        Assert.NotNull(Reason(SeriesCatalog.Brent, Today.AddDays(-8)));

        // The November average is the newest there can be in late December.
        Assert.Null(Reason(SeriesCatalog.EuriborMonthly[0], new DateOnly(2026, 11, 1)));
        Assert.NotNull(Reason(SeriesCatalog.EuriborMonthly[0], new DateOnly(2026, 10, 1)));
    }

    [Fact]
    public void Source_that_was_not_read_for_days_is_stale()
    {
        var status = new SourceStatus(Now.AddDays(-4), Now.AddDays(-4), null);

        Assert.Contains("Not updated since", Freshness.StaleReason(status, new TestTime(Now).Clock()));
    }

    [Fact]
    public void Summary_reports_the_deposit_rate_change_from_the_samples()
    {
        var line = Assert.Single(Summary(Snapshot(SeriesCatalog.DepositRate, "%",
            [.. EcbSeriesSource.Parse(Sample.Read("ecb-deposit-rate.csv"))])));

        Assert.Equal("The ECB deposit rate went up from 2.50% to 2.75% on 23 Dec 2026.", line);
    }

    [Fact]
    public void Summary_does_not_repeat_an_older_deposit_rate_change()
    {
        var line = Assert.Single(Summary(Snapshot(SeriesCatalog.DepositRate, "%",
            [new(Today.AddDays(-9), 2.5m), new(Today.AddDays(-8), 2.75m), new(Today, 2.75m)])));

        Assert.Equal("The ECB deposit rate did not change. It is 2.75%.", line);
    }

    [Fact]
    public void Summary_lists_large_moves_first_and_groups_small_ones()
    {
        var lines = Summary(
            Snapshot(SeriesCatalog.EurUsd, "USD", [new(new(2026, 12, 17), 1.0711m), new(new(2026, 12, 24), 1.0695m)]),
            Snapshot(SeriesCatalog.Brent, "USD", [new(new(2026, 12, 17), 100m), new(new(2026, 12, 24), 95m)]));

        Assert.Equal(
            ["Brent oil fell 5.0% to 95.00 USD (17 Dec to 24 Dec).", "Little changed over the week: EUR/USD (−0.1%)."],
            lines);
    }

    [Fact]
    public void Summary_mentions_a_monthly_average_only_when_it_arrived_this_week()
    {
        Observation[] values = [new(new(2026, 10, 1), 2.635m), new(new(2026, 11, 1), 2.787m)];
        var monthly = SeriesCatalog.EuriborMonthly[0];

        Assert.Equal("New Euribor averages for Nov 2026: 3 months 2.787% (+0.152 pp).",
            Assert.Single(Summary(Snapshot(monthly, "%", values, newestWasAdded: Now.AddDays(-2)))));
        Assert.Empty(Summary(Snapshot(monthly, "%", values, newestWasAdded: Now.AddDays(-9))));
        Assert.Empty(Summary(Snapshot(monthly, "%", values, newestWasAdded: null)));
    }

    [Fact]
    public void Summary_reports_new_inflation_figures()
    {
        var euroArea = Snapshot(SeriesCatalog.Inflation[0], "%",
            [.. EcbSeriesSource.Parse(Sample.Read("ecb-inflation.csv"))], newestWasAdded: Now.AddDays(-2));

        Assert.Equal("New inflation figures for Nov 2026: Euro area 3.7% (−0.3 pp).", Assert.Single(Summary(euroArea)));
    }

    [Fact]
    public void Inflation_is_not_stale_while_waiting_for_the_late_january_figure()
    {
        string? Reason(DateTimeOffset now) => Freshness.StaleReason(
            SeriesCatalog.Inflation[1], new StoredSeries("%", [new(new(2026, 12, 1), 3m)], null),
            new SourceStatus(now, now, null), new TestTime(now).Clock());

        // Eurostat's final January figure comes on 24 Feb 2027.
        Assert.Null(Reason(new(2027, 2, 25, 6, 0, 0, TimeSpan.Zero)));
        Assert.NotNull(Reason(new(2027, 3, 5, 6, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Changes_cover_the_last_step_and_the_chosen_period()
    {
        var brent = Snapshot(SeriesCatalog.Brent, "USD",
            [new(new(2026, 11, 25), 80m), new(new(2026, 12, 18), 90m), new(new(2026, 12, 23), 95m), new(new(2026, 12, 24), 100m)]);
        IEnumerable<string> Lines(string period) => ValueChanges.Lines(brent, Today, ChartPeriod.Find(period));

        Assert.Equal(["+5.3% since 23 Dec 2026", "+11.1% since 18 Dec 2026"], Lines("1w"));
        Assert.Equal(["+5.3% since 23 Dec 2026", "+25.0% since 25 Nov 2026"], Lines("1m"));
    }

    [Fact]
    public void Changes_do_not_repeat_the_last_step_or_compare_a_value_with_itself()
    {
        var old = Snapshot(SeriesCatalog.Brent, "USD", [new(new(2026, 12, 1), 80m), new(new(2026, 12, 8), 100m)]);

        Assert.Equal(["+25.0% since 1 Dec 2026"], ValueChanges.Lines(old, Today, ChartPeriod.Find("1w")));
        Assert.Equal(["+25.0% since 1 Dec 2026"], ValueChanges.Lines(old, Today, ChartPeriod.Find("1y")));
    }

    [Fact]
    public void Deposit_rate_shows_its_last_change_and_the_chosen_period()
    {
        var rate = Snapshot(SeriesCatalog.DepositRate, "%",
            [new(new(2026, 6, 1), 2.25m), new(new(2026, 9, 1), 2.5m), new(new(2026, 12, 23), 2.75m), new(Today, 2.75m)]);

        Assert.Equal(["+0.25 pp on 23 Dec 2026", "+0.50 pp since 1 Jun 2026"], ValueChanges.Lines(rate, Today, ChartPeriod.Find("6m")));
    }

    [Fact]
    public void Long_chart_keeps_its_first_value_and_the_last_of_each_week()
    {
        // Every day for ten years. The period starts on Monday 26 Dec 2016, and that week ends on 1 Jan 2017.
        var chart = ChartModel.Create(
            [new("a", [.. Enumerable.Range(0, 4000).Select(i => new Observation(Today.AddDays(i - 3999), i))])],
            Today, ChartPeriod.Find("10y"))!;

        Assert.Equal([new(2016, 12, 26), new(2017, 1, 1), new(2017, 1, 8)], chart.Rows.Take(3).Select(r => r.Date));
        Assert.Equal(Today, chart.Rows[^1].Date);
    }

    [Fact]
    public void Summary_puts_the_daily_euribor_rates_in_one_line()
    {
        var lines = Summary(
            Snapshot(SeriesCatalog.EuriborDaily[0], "%", [.. BundesbankSeriesSource.Parse(Sample.Read("bundesbank-euribor-3m.csv"))]),
            Snapshot(SeriesCatalog.EuriborDaily[2], "%", [new(new(2026, 12, 15), 3.306m), new(new(2026, 12, 22), 3.352m)]));

        Assert.Equal(["Euribor (15 Dec to 22 Dec): 3 months 2.939% (−0.002 pp), 12 months 3.352% (+0.046 pp)."], lines);
    }

    [Fact]
    public void Summary_does_not_compare_stale_series()
    {
        var stale = Snapshot(SeriesCatalog.Brent, "USD", [new(new(2026, 12, 1), 100m), new(new(2026, 12, 8), 50m)])
            with { StaleReason = "old" };

        Assert.Equal("Not compared, because the data is missing or old: Brent oil.", Assert.Single(Summary(stale)));
    }

    [Fact]
    public void Week_comparison_needs_a_value_from_about_a_week_earlier()
    {
        Observation newest = new(new(2026, 12, 24), 2m);

        Assert.Equal(new(2026, 12, 16), WeeklySummary.WeekBefore([new(new(2026, 12, 16), 1m), new(new(2026, 12, 18), 1m), newest])?.Date);
        Assert.Null(WeeklySummary.WeekBefore([new(new(2026, 11, 2), 1m), newest]));
        Assert.Null(WeeklySummary.WeekBefore([]));
    }

    [Fact]
    public void First_load_does_not_count_as_a_new_value()
    {
        using var database = new TestDatabase();
        Observation october = new(new(2026, 10, 1), 2.6m), november = new(new(2026, 11, 1), 2.7m);

        database.Store.SaveSeries("s", new FetchedSeries("%", [october]), Now);
        Assert.Null(database.Store.GetSeries("s").NewestWasAdded);

        database.Store.SaveSeries("s", new FetchedSeries("%", [october, november]), Now.AddDays(1));
        Assert.Equal(Now.AddDays(1), database.Store.GetSeries("s").NewestWasAdded);

        // A corrected value replaces the old one without looking new.
        database.Store.SaveSeries("s", new FetchedSeries("%", [october, november with { Value = 2.8m }]), Now.AddDays(2));
        var stored = database.Store.GetSeries("s");
        Assert.Equal([2.6m, 2.8m], stored.Observations.Select(o => o.Value));
        Assert.Equal(Now.AddDays(1), stored.NewestWasAdded);
    }

    [Fact]
    public void Chart_covers_the_period_up_to_today_and_keeps_missing_values_empty()
    {
        var chart = ChartModel.Create(
            [new("a", [new(Today.AddDays(-100), 1m), new(Today.AddDays(-50), 3m)]), new("b", [new(Today.AddDays(-100), 2m)])],
            Today, ChartPeriod.Find("1y"))!;

        Assert.Equal([0, 50], chart.Rows.Select(r => r.X));
        Assert.Equal([3m, null], chart.Rows[1].Values);
        Assert.Equal(["M0 100L50 0", "M0 50"], chart.Paths);
        Assert.Equal(["1.0", "1.5", "2.0", "2.5", "3.0"], chart.YTicks.Select(t => t.Label));
    }

    [Fact]
    public void Step_chart_keeps_the_exact_day_of_each_change()
    {
        var chart = ChartModel.Create(
            [new("rate", [.. Enumerable.Range(0, 3000).Select(i => new Observation(Today.AddDays(i - 2999), i < 2997 ? 2.5m : 2.75m))])],
            Today, ChartPeriod.Find("5y"), isStep: true)!;

        Assert.Equal([Today.AddYears(-5), Today.AddDays(-2), Today], chart.Rows.Select(r => r.Date));
    }

    [Fact]
    public void Short_chart_starts_with_the_last_value_before_the_period()
    {
        // The week starts on a Saturday, so the value in force then is Friday's.
        var chart = ChartModel.Create(
            [new("a", [new(new(2026, 12, 17), 1m), new(new(2026, 12, 18), 2m), new(new(2026, 12, 21), 3m), new(new(2026, 12, 22), 4m)])],
            new(2026, 12, 26), ChartPeriod.Find("1w"))!;

        Assert.Equal([18, 21, 22], chart.Rows.Select(r => r.Date.Day));
        Assert.Equal(["26 Dec", "24 Dec", "22 Dec", "20 Dec", "18 Dec"], chart.XTicks.Select(t => t.Label));
    }

    [Fact]
    public void Short_chart_without_new_values_is_not_drawn() =>
        Assert.Null(ChartModel.Create(
            [new("a", [new(Today.AddDays(-20), 1m), new(Today.AddDays(-10), 2m)])], Today, ChartPeriod.Find("1w")));

    [Fact]
    public void Monthly_values_keep_at_least_a_year()
    {
        Assert.Equal("1y", ChartPeriod.Find("1w").ForMonthlyValues.Key);
        Assert.Equal("5y", ChartPeriod.Find("5y").ForMonthlyValues.Key);

        // Values are dated on the first of their month; the year starts inside December 2025.
        var chart = ChartModel.Create(
            [new("a", [.. Enumerable.Range(0, 24).Select(i => new Observation(new DateOnly(2024, 12, 1).AddMonths(i), i))])],
            new(2026, 12, 26), ChartPeriod.Find("1y"))!;
        Assert.Equal(new DateOnly(2025, 12, 1), chart.Rows[0].Date);
        Assert.Equal(12, chart.Rows.Count);
    }

    private static IReadOnlyList<string> Summary(params SeriesSnapshot[] series) => WeeklySummary.Build(series, [], Today, Now);

    private static SeriesSnapshot Snapshot(
        SeriesDefinition definition, string unit, Observation[] observations, DateTimeOffset? newestWasAdded = null) =>
        new(definition, new StoredSeries(unit, observations, newestWasAdded), Ok, StaleReason: null);
}
