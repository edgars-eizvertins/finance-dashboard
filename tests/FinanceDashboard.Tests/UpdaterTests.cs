using FinanceDashboard.Dashboard;
using FinanceDashboard.Sources;
using FinanceDashboard.Updates;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinanceDashboard.Tests;

public sealed class UpdaterTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly TestTime _time = new(Sample.SavedAt);
    private readonly FakeSeriesSource _ecb = new(SeriesSource.Ecb);
    private readonly FakeSeriesSource _bundesbank = new(SeriesSource.Bundesbank);
    private readonly FakeSeriesSource _yahoo = new(SeriesSource.Yahoo);
    private readonly FakeCalendarSource _calendar = new();
    private readonly Updater _updater;

    public UpdaterTests()
    {
        var catalog = new SeriesCatalog(Options.Create(new WatchlistOptions()));
        _updater = new Updater(catalog, [_ecb, _bundesbank, _yahoo], [_calendar], _database.Store, _time.Clock(),
            Options.Create(new DashboardOptions()), NullLogger<Updater>.Instance);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Failed_source_keeps_its_last_value_and_is_marked_stale()
    {
        await Update();
        Assert.Null(StaleReason(SeriesCatalog.Brent));

        _yahoo.Error = new HttpRequestException("Response status code does not indicate success: 429");
        _time.Now = _time.Now.AddDays(1);
        await Update();

        Assert.Equal(100m, Assert.Single(_database.Store.GetSeries("brent").Observations).Value);
        Assert.Contains("429", StaleReason(SeriesCatalog.Brent));
        Assert.Contains("stored on 26 Dec 2026, 15:00", StaleReason(SeriesCatalog.Brent));
        Assert.Null(StaleReason(SeriesCatalog.EurUsd)); // The other source is not affected.
    }

    [Fact]
    public async Task Source_that_works_again_is_no_longer_stale()
    {
        _yahoo.Error = new FormatException("changed format");
        await Update();
        Assert.Contains("Nothing is stored yet", StaleReason(SeriesCatalog.Brent));

        _yahoo.Error = null;
        _time.Now += Updater.RetryDelay;
        await Update();

        Assert.Null(StaleReason(SeriesCatalog.Brent));
    }

    [Fact]
    public async Task Sources_are_read_once_a_day_after_the_update_time()
    {
        await Update();
        _time.Now = new DateTimeOffset(2026, 12, 27, 4, 59, 0, TimeSpan.Zero); // 06:59 in Riga
        await Update();
        Assert.Equal(1, _yahoo.Requests);

        _time.Now = new DateTimeOffset(2026, 12, 27, 5, 0, 0, TimeSpan.Zero); // 07:00 in Riga
        await Update();
        await Update();
        Assert.Equal(2, _yahoo.Requests);
        Assert.Equal(2, _ecb.RequestsFor(SeriesCatalog.DepositRate));
    }

    [Fact]
    public async Task Daily_euribor_and_eur_usd_are_read_again_after_every_interval_and_the_others_are_not()
    {
        var interval = new DashboardOptions().FrequentUpdateInterval;
        await Update();

        _time.Now += interval - TimeSpan.FromMinutes(1);
        await Update();
        Assert.Equal(1, _bundesbank.Requests);
        Assert.Equal(1, _ecb.RequestsFor(SeriesCatalog.EurUsd));

        _time.Now += TimeSpan.FromMinutes(2);
        await Update();
        await Update();
        Assert.Equal(2, _bundesbank.Requests);
        Assert.Equal(2, _ecb.RequestsFor(SeriesCatalog.EurUsd));

        _time.Now += interval + TimeSpan.FromMinutes(1);
        await Update();
        Assert.Equal(3, _bundesbank.Requests);
        Assert.Equal(3, _ecb.RequestsFor(SeriesCatalog.EurUsd));
        Assert.Equal(1, _yahoo.Requests);
        Assert.Equal(1, _ecb.RequestsFor(SeriesCatalog.DepositRate));
        Assert.Equal(1, _ecb.RequestsFor(SeriesCatalog.EuriborMonthly[0]));
    }

    [Fact]
    public async Task Failed_daily_euribor_waits_for_the_retry_delay()
    {
        _bundesbank.Error = new HttpRequestException("down");
        await Update();
        _time.Now += Updater.RetryDelay - TimeSpan.FromMinutes(1);
        await Update();
        Assert.Equal(1, _bundesbank.Requests);

        _time.Now += TimeSpan.FromMinutes(1);
        await Update();
        Assert.Equal(2, _bundesbank.Requests);
    }

    [Fact]
    public async Task Failed_source_is_not_asked_again_before_the_retry_delay()
    {
        _yahoo.Error = new HttpRequestException("down");
        await Update();
        _time.Now += Updater.RetryDelay - TimeSpan.FromMinutes(1);
        await Update();
        Assert.Equal(1, _yahoo.Requests);

        _time.Now += TimeSpan.FromMinutes(1);
        await Update();
        Assert.Equal(2, _yahoo.Requests);
    }

    [Fact]
    public async Task Moved_meeting_is_replaced_but_a_failed_calendar_keeps_its_dates()
    {
        await Update();
        _calendar.Date = new DateOnly(2027, 2, 11);
        _time.Now = _time.Now.AddDays(1);
        await Update();
        Assert.Equal(new DateOnly(2027, 2, 11), Assert.Single(_database.Store.GetEvents(Sample.SavedOn)).Date);

        _calendar.Error = new FormatException("changed page");
        _time.Now = _time.Now.AddDays(1);
        await Update();

        Assert.Single(_database.Store.GetEvents(Sample.SavedOn));
        Assert.NotNull(Freshness.StaleReason(_database.Store.GetStatus(_calendar.Id), _time.Clock()));
    }

    private Task Update() => _updater.UpdateDueAsync(CancellationToken.None);

    private string? StaleReason(SeriesDefinition series) => Freshness.StaleReason(
        series, _database.Store.GetSeries(series.Id), _database.Store.GetStatus(series.Id), _time.Clock());

    private sealed class FakeSeriesSource(SeriesSource kind) : ISeriesSource
    {
        public SeriesSource Kind => kind;
        public Exception? Error { get; set; }
        public int Requests => _requests.Values.DefaultIfEmpty().Max();
        public int RequestsFor(SeriesDefinition series) => _requests.GetValueOrDefault(series.SourceKey);

        private readonly Dictionary<string, int> _requests = [];

        public Task<FetchedSeries> FetchAsync(string sourceKey, CancellationToken cancellationToken)
        {
            _requests[sourceKey] = _requests.GetValueOrDefault(sourceKey) + 1;
            return Error is null
                ? Task.FromResult(new FetchedSeries("USD", [new(new DateOnly(2026, 12, 24), 100m)]))
                : Task.FromException<FetchedSeries>(Error);
        }
    }

    private sealed class FakeCalendarSource : ICalendarSource
    {
        public string Id => "calendar-test";
        public string Name => "Test";
        public string PageUrl => "https://example.test";
        public DateOnly Date { get; set; } = new(2027, 2, 4);
        public Exception? Error { get; set; }

        public Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateOnly today, CancellationToken cancellationToken) =>
            Error is null
                ? Task.FromResult<IReadOnlyList<CalendarEvent>>([new(Date, "Decision")])
                : Task.FromException<IReadOnlyList<CalendarEvent>>(Error);
    }
}
