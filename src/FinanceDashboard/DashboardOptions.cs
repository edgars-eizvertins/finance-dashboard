namespace FinanceDashboard;

public sealed class DashboardOptions
{
    public string DatabasePath { get; set; } = "data/finance.db";

    /// <summary>Decides what "today" is and when the daily update runs.</summary>
    public string TimeZone { get; set; } = "Europe/Riga";

    public TimeOnly DailyUpdateTime { get; set; } = new(7, 0);

    /// <summary>Later than the rest, because the Bundesbank publishes a day's Euribor the next morning.</summary>
    public TimeOnly EuriborUpdateTime { get; set; } = new(12, 0);
}

/// <summary>Bound from watchlist.json, which is a file of its own so that it can be replaced whole.</summary>
public sealed class WatchlistOptions
{
    /// <summary>Marks the list on the page as examples that nobody has chosen yet.</summary>
    public bool Placeholder { get; set; }

    public List<WatchlistItem> Items { get; set; } = [];
}

public sealed class WatchlistItem
{
    public string Symbol { get; set; } = "";
    public string Name { get; set; } = "";
}
