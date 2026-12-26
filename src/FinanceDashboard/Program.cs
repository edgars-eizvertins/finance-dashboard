using System.Net;
using FinanceDashboard;
using FinanceDashboard.Components;
using FinanceDashboard.Dashboard;
using FinanceDashboard.Sources;
using FinanceDashboard.Storage;
using FinanceDashboard.Updates;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("watchlist.json", optional: false);

builder.Services.Configure<DashboardOptions>(builder.Configuration.GetSection("Dashboard"));
builder.Services.Configure<WatchlistOptions>(builder.Configuration.GetSection("Watchlist"));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LocalClock>();
builder.Services.AddSingleton<SeriesCatalog>();
builder.Services.AddSingleton(services => new DashboardStore(Path.Combine(
    builder.Environment.ContentRootPath, services.GetRequiredService<IOptions<DashboardOptions>>().Value.DatabasePath)));

builder.Services.AddSingleton(_ =>
{
    // One client for the life of the app; the connection lifetime makes it notice DNS changes.
    var http = new HttpClient(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    })
    { Timeout = TimeSpan.FromSeconds(60) };
    http.DefaultRequestHeaders.UserAgent.ParseAdd("finance-dashboard/1.0");
    return http;
});
builder.Services.AddSingleton<ISeriesSource, EcbSeriesSource>();
builder.Services.AddSingleton<ISeriesSource, BundesbankSeriesSource>();
builder.Services.AddSingleton<ISeriesSource, YahooSeriesSource>();
builder.Services.AddSingleton<ICalendarSource, EcbCalendarSource>();
builder.Services.AddSingleton<ICalendarSource, FedCalendarSource>();
builder.Services.AddSingleton<ICalendarSource, EurostatCalendarSource>();

builder.Services.AddSingleton<DashboardReader>();
builder.Services.AddSingleton<Updater>();
builder.Services.AddHostedService<UpdateWorker>();
builder.Services.AddRazorComponents();

var app = builder.Build();

// Fail at the start, with a clear message, when the configuration or the database is unusable.
app.Services.GetRequiredService<SeriesCatalog>();
app.Services.GetRequiredService<DashboardStore>();

app.UseAntiforgery();
app.MapStaticAssets();
app.MapGet("/healthz", (DashboardStore store) =>
{
    // Covers the app and its database, not the sources: restarting would not repair a source.
    store.GetStatus("healthz");
    return "ok";
});
app.MapRazorComponents<App>();

app.Run();
