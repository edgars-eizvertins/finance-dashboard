using FinanceDashboard.Sources;

namespace FinanceDashboard.Dashboard;

/// <param name="Key">The value in the page address, such as <c>?period=1m</c>.</param>
public sealed record ChartPeriod(string Key, string Label, int Months, int Days = 0)
{
    private static readonly ChartPeriod OneYear = new("1y", "1 year", 12);

    public static ChartPeriod Default { get; } = new("1m", "1 month", 1);

    public static IReadOnlyList<ChartPeriod> All { get; } =
    [
        new("1w", "1 week", 0, 7),
        Default,
        new("6m", "6 months", 6),
        OneYear,
        new("5y", "5 years", 60),
        new("10y", "10 years", 120),
    ];

    /// <summary>Long daily series are thinned to the last value of each week.</summary>
    public bool IsThinned => Months >= 60;

    /// <summary>A shorter period would hold too few monthly values to draw a line.</summary>
    public ChartPeriod ForMonthlyValues => Months < OneYear.Months ? OneYear : this;

    public DateOnly Start(DateOnly today) => today.AddMonths(-Months).AddDays(-Days);

    /// <summary>Starts with the value that was the newest when the period began, even if it is a little older.</summary>
    public IReadOnlyList<Observation> Values(IReadOnlyList<Observation> observations, DateOnly today)
    {
        var start = Start(today);
        return [.. observations.Skip(observations.Count(o => o.Date <= start) - 1)];
    }

    public static ChartPeriod Find(string? key) => All.FirstOrDefault(p => p.Key == key) ?? Default;
}
