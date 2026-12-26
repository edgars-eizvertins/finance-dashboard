using System.Globalization;
using FinanceDashboard.Sources;
using Microsoft.Data.Sqlite;

namespace FinanceDashboard.Storage;

/// <summary>How the last attempts to read one source went. <c>LastError</c> is null after a success.</summary>
public sealed record SourceStatus(DateTimeOffset LastAttempt, DateTimeOffset? LastSuccess, string? LastError);

/// <param name="NewestWasAdded">
/// When the newest value first arrived, or null if it came with the first load, which says
/// nothing about when it was published.
/// </param>
public sealed record StoredSeries(string Unit, IReadOnlyList<Observation> Observations, DateTimeOffset? NewestWasAdded);

public sealed record StoredEvent(string SourceId, DateOnly Date, string Title);

/// <summary>SQLite storage. Failed updates only touch the status, so stored values always survive.</summary>
public sealed class DashboardStore
{
    private readonly string _connectionString;

    public DashboardStore(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();

        using var connection = Open();
        Execute(connection, """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS source_status (
                source_id TEXT PRIMARY KEY, last_attempt TEXT NOT NULL, last_success TEXT, last_error TEXT, unit TEXT);
            CREATE TABLE IF NOT EXISTS observations (
                series_id TEXT NOT NULL, date TEXT NOT NULL, value TEXT NOT NULL, first_seen TEXT NOT NULL,
                PRIMARY KEY (series_id, date)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS events (
                source_id TEXT NOT NULL, date TEXT NOT NULL, title TEXT NOT NULL,
                PRIMARY KEY (source_id, date, title)) WITHOUT ROWID;
            """);
    }

    public void SaveSeries(string seriesId, FetchedSeries series, DateTimeOffset now)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        // Unchanged rows are not written again, to go easy on the Pi's SD card.
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO observations (series_id, date, value, first_seen) VALUES ($id, $date, $value, $now)
            ON CONFLICT DO UPDATE SET value = excluded.value WHERE value <> excluded.value
            """;
        command.Parameters.AddWithValue("$id", seriesId);
        command.Parameters.AddWithValue("$now", ToText(now));
        var date = command.Parameters.Add("$date", SqliteType.Text);
        var value = command.Parameters.Add("$value", SqliteType.Text);
        foreach (var observation in series.Observations)
        {
            date.Value = ToText(observation.Date);
            value.Value = observation.Value.ToString(CultureInfo.InvariantCulture);
            command.ExecuteNonQuery();
        }

        SaveSuccess(connection, seriesId, series.Unit, now);
        transaction.Commit();
    }

    /// <summary>Replaces the source's coming events, so that a moved or cancelled meeting disappears.</summary>
    public void SaveEvents(string sourceId, IReadOnlyList<CalendarEvent> events, DateOnly today, DateTimeOffset now)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        Execute(connection, "DELETE FROM events WHERE source_id = $id AND date >= $today",
            ("$id", sourceId), ("$today", ToText(today)));
        foreach (var e in events)
        {
            Execute(connection, "INSERT OR IGNORE INTO events (source_id, date, title) VALUES ($id, $date, $title)",
                ("$id", sourceId), ("$date", ToText(e.Date)), ("$title", e.Title));
        }

        SaveSuccess(connection, sourceId, unit: null, now);
        transaction.Commit();
    }

    public void SaveFailure(string sourceId, string error, DateTimeOffset now)
    {
        using var connection = Open();
        Execute(connection, """
            INSERT INTO source_status (source_id, last_attempt, last_error) VALUES ($id, $now, $error)
            ON CONFLICT DO UPDATE SET last_attempt = excluded.last_attempt, last_error = excluded.last_error
            """, ("$id", sourceId), ("$now", ToText(now)), ("$error", error));
    }

    public SourceStatus? GetStatus(string sourceId)
    {
        using var connection = Open();
        using var command = Command(connection,
            "SELECT last_attempt, last_success, last_error FROM source_status WHERE source_id = $id", ("$id", sourceId));
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new SourceStatus(ToTime(reader.GetString(0)),
                reader.IsDBNull(1) ? null : ToTime(reader.GetString(1)),
                reader.IsDBNull(2) ? null : reader.GetString(2))
            : null;
    }

    public StoredSeries GetSeries(string seriesId)
    {
        using var connection = Open();
        using var command = Command(connection,
            "SELECT date, value, first_seen FROM observations WHERE series_id = $id ORDER BY date", ("$id", seriesId));
        var observations = new List<Observation>();
        DateTimeOffset firstLoad = DateTimeOffset.MaxValue, newestSeen = default;
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                observations.Add(new Observation(
                    DateOnly.ParseExact(reader.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    decimal.Parse(reader.GetString(1), CultureInfo.InvariantCulture)));
                newestSeen = ToTime(reader.GetString(2));
                if (newestSeen < firstLoad)
                    firstLoad = newestSeen;
            }
        }

        using var unit = Command(connection, "SELECT unit FROM source_status WHERE source_id = $id", ("$id", seriesId));
        return new StoredSeries(unit.ExecuteScalar() as string ?? "", observations,
            newestSeen > firstLoad ? newestSeen : null);
    }

    public IReadOnlyList<StoredEvent> GetEvents(DateOnly from)
    {
        using var connection = Open();
        using var command = Command(connection,
            "SELECT source_id, date, title FROM events WHERE date >= $from ORDER BY date, source_id", ("$from", ToText(from)));
        using var reader = command.ExecuteReader();
        var events = new List<StoredEvent>();
        while (reader.Read())
        {
            events.Add(new StoredEvent(reader.GetString(0),
                DateOnly.ParseExact(reader.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture), reader.GetString(2)));
        }

        return events;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static void SaveSuccess(SqliteConnection connection, string sourceId, string? unit, DateTimeOffset now) =>
        Execute(connection, """
            INSERT INTO source_status (source_id, last_attempt, last_success, last_error, unit) VALUES ($id, $now, $now, NULL, $unit)
            ON CONFLICT DO UPDATE SET
                last_attempt = excluded.last_attempt, last_success = excluded.last_success, last_error = NULL, unit = excluded.unit
            """, ("$id", sourceId), ("$now", ToText(now)), ("$unit", unit));

    private static void Execute(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        command.ExecuteNonQuery();
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private static string ToText(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string ToText(DateTimeOffset time) => time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ToTime(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
}
