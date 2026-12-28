namespace FinanceDashboard;

public sealed class DashboardOptions
{
    public string DatabasePath { get; set; } = "data/finance.db";

    /// <summary>Decides what "today" is and when the daily update runs.</summary>
    public string TimeZone { get; set; } = "Europe/Riga";

    public TimeOnly DailyUpdateTime { get; set; } = new(7, 0);

    /// <summary>
    /// For daily Euribor and EUR/USD, which are published during the day. The hour varies for Euribor:
    /// usually in the morning, but in the afternoon after the Christmas holidays of 2026.
    /// </summary>
    public TimeSpan FrequentUpdateInterval { get; set; } = TimeSpan.FromHours(3);
}

/// <summary>Bound from watchlist.json, which is a file of its own so that it can be replaced whole.</summary>
public sealed class WatchlistOptions
{
    public List<WatchlistItem> Items { get; set; } = [];
}

public sealed class WatchlistItem
{
    public string Symbol { get; set; } = "";
    public string Name { get; set; } = "";
}
