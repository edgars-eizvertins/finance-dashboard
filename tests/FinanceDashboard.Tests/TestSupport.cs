using FinanceDashboard.Storage;
using Microsoft.Extensions.Options;

namespace FinanceDashboard.Tests;

internal static class Sample
{
    /// <summary>The moment the files in Samples were downloaded, a Saturday.</summary>
    public static readonly DateTimeOffset SavedAt = new(2026, 12, 26, 13, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly SavedOn = new(2026, 12, 26);

    public static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", name));
}

internal sealed class TestTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;

    public LocalClock Clock() => new(this, Options.Create(new DashboardOptions()));
}

/// <summary>A database file that is deleted after the test.</summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("finance-dashboard-test-").FullName;

    public TestDatabase() => Store = new DashboardStore(DatabasePath);

    public string DatabasePath => Path.Combine(_folder, "test.db");

    public DashboardStore Store { get; }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
    }
}
