using System.Net;
using FinanceDashboard.Sources;
using FinanceDashboard.Updates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinanceDashboard.Tests;

/// <summary>Renders the real page from a prepared database, with the update job switched off.</summary>
public sealed class PageTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly WebApplicationFactory<Updater> _app;

    public PageTests() => _app = new WebApplicationFactory<Updater>().WithWebHostBuilder(host => host
        .UseSetting("Dashboard:DatabasePath", _database.DatabasePath)
        .ConfigureTestServices(services =>
        {
            services.RemoveAll<Microsoft.Extensions.Hosting.IHostedService>();
            services.AddSingleton<TimeProvider>(new TestTime(Sample.SavedAt));
        }));

    public void Dispose()
    {
        _app.Dispose();
        _database.Dispose();
    }

    [Fact]
    public async Task Empty_database_shows_no_values_and_says_it_is_loading()
    {
        var html = await GetPage("/");

        Assert.Contains("Loading the first data", html);
        Assert.Contains("Not enough data for a chart of this period", html);
    }

    [Fact]
    public async Task Value_is_shown_with_its_date_source_and_stale_mark()
    {
        _database.Store.SaveSeries("brent",
            YahooSeriesSource.Parse(Sample.Read("yahoo-brent.json"), "BZ=F", Sample.SavedAt), Sample.SavedAt.AddHours(-3));
        _database.Store.SaveFailure("brent", "HTTP 429", Sample.SavedAt);

        var html = await GetPage("/?period=5y");

        Assert.Contains("90.80 USD", html);
        Assert.Contains("24 Dec 2026", html);
        Assert.Contains("https://finance.yahoo.com/quote/BZ%3DF", html);
        Assert.Contains("The last update failed (HTTP 429). Showing what was stored on 26 Dec 2026, 12:00.", html);
    }

    [Theory]
    [InlineData("/", "1m")]
    [InlineData("/?period=abc", "1m")]
    [InlineData("/?period=1w", "1w")]
    [InlineData("/?period=6m", "6m")]
    public async Task Chosen_period_is_marked_and_one_month_is_the_default(string url, string selected)
    {
        Assert.Contains($"""<a href="?period={selected}#charts" aria-current="true">""", await GetPage(url));
    }

    [Fact]
    public async Task Rates_in_one_block_name_their_source_once()
    {
        foreach (var (series, value) in SeriesCatalog.Inflation.Zip([3.7m, 3.5m]))
            _database.Store.SaveSeries(series.Id, new FetchedSeries("%", [new(new(2026, 10, 1), 3m), new(new(2026, 11, 1), value)]), Sample.SavedAt);

        var html = await GetPage("/");
        var block = html[html.IndexOf("id=\"inflation\"", StringComparison.Ordinal)..];
        block = block[..block.IndexOf("</section>", StringComparison.Ordinal)];

        Assert.Contains("3.7%", block);
        Assert.Contains("3.5%", block);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(block, "ECB Data Portal"));
        Assert.Contains("HICP.M.LV.N.000000.4D0.ANR", block);
    }

    [Fact]
    public async Task Health_check_answers() => Assert.Equal("ok", await GetPage("/healthz"));

    private async Task<string> GetPage(string url) => WebUtility.HtmlDecode(await _app.CreateClient().GetStringAsync(url));
}
