using System.Globalization;
using System.Text;
using FinanceDashboard.Sources;

namespace FinanceDashboard.Dashboard;

public sealed record ChartLine(string Name, IReadOnlyList<Observation> Observations);

public sealed record ChartTick(double Position, string Label);

/// <param name="X">Percent from the left edge.</param>
/// <param name="Values">One per line; null where that line has no value on this date.</param>
/// <param name="Ys">Percent from the top edge, matching <paramref name="Values"/>.</param>
public sealed record ChartRow(DateOnly Date, double X, IReadOnlyList<decimal?> Values, IReadOnlyList<double?> Ys);

/// <summary>
/// The geometry of a line chart. Everything is in percent of the plot area, so the drawing can
/// stretch to any width while the labels keep their size.
/// </summary>
public sealed class ChartModel
{
    public required IReadOnlyList<string> Names { get; init; }
    public required IReadOnlyList<string> Paths { get; init; }
    public required IReadOnlyList<ChartRow> Rows { get; init; }
    public required IReadOnlyList<ChartTick> XTicks { get; init; }
    public required IReadOnlyList<ChartTick> YTicks { get; init; }
    public required bool IsStep { get; init; }

    /// <param name="isStep">The value holds until the next one, as with an official rate.</param>
    public static ChartModel? Create(IReadOnlyList<ChartLine> lines, DateOnly today, ChartPeriod period, bool isStep = false)
    {
        var visible = lines.Select(l => Since(l.Observations, period.Start(today)))
            .Select(v => isStep ? ChangesOnly(v) : period.IsThinned ? Thin(v) : v)
            .ToList();
        var all = visible.SelectMany(v => v).ToList();
        if (all.Count < 2)
            return null;

        // Runs to today rather than to the newest value, so that old data shows as a gap.
        var start = all.Min(o => o.Date);
        var days = (double)(today.DayNumber - start.DayNumber);
        double X(DateOnly date) => days == 0 ? 0 : (date.DayNumber - start.DayNumber) / days * 100;

        var (low, high, step) = NiceScale(all.Min(o => o.Value), all.Max(o => o.Value));
        double Y(decimal value) => 100 - (double)((value - low) / (high - low)) * 100;

        var byDate = visible.Select(v => v.ToDictionary(o => o.Date, o => o.Value)).ToList();
        var rows = all.Select(o => o.Date).Distinct().Order().Select(date =>
        {
            decimal?[] values = [.. byDate.Select(d => d.TryGetValue(date, out var value) ? value : (decimal?)null)];
            return new ChartRow(date, X(date), values, [.. values.Select(v => v is { } value ? Y(value) : (double?)null)]);
        }).ToList();

        return new ChartModel
        {
            Names = [.. lines.Select(l => l.Name)],
            Paths = [.. visible.Select(v => Path(v, X, Y, isStep))],
            Rows = rows,
            XTicks = [.. DateTicks(start, today, period).Select(t => new ChartTick(X(t.Date), t.Label))],
            YTicks = [.. Enumerable.Range(0, (int)((high - low) / step) + 1).Select(i => low + i * step)
                .Select(v => new ChartTick(Y(v), v.ToString("#,0." + new string('0', TrimmedScale(step)), CultureInfo.InvariantCulture)))],
            IsStep = isStep,
        };
    }

    /// <summary>Starts with the value that was the newest when the period began, even if it is a little older.</summary>
    private static IReadOnlyList<Observation> Since(IReadOnlyList<Observation> observations, DateOnly start) =>
        [.. observations.Skip(observations.Count(o => o.Date <= start) - 1)];

    private static IReadOnlyList<Observation> Thin(IReadOnlyList<Observation> observations) =>
        observations.Count < 300
            ? observations
            : [.. observations.GroupBy(o => (o.Date.DayNumber - 1) / 7).Select(week => week.Last())];

    /// <summary>The first value, every change after it, and the newest value.</summary>
    private static IReadOnlyList<Observation> ChangesOnly(IReadOnlyList<Observation> observations)
    {
        var result = new List<Observation>();
        foreach (var o in observations)
        {
            if (result.Count == 0 || result[^1].Value != o.Value)
                result.Add(o);
        }

        if (result.Count > 0 && result[^1].Date != observations[^1].Date)
            result.Add(observations[^1]);
        return result;
    }

    private static string Path(IReadOnlyList<Observation> points, Func<DateOnly, double> x, Func<decimal, double> y, bool isStep)
    {
        var path = new StringBuilder();
        foreach (var point in points)
        {
            if (path.Length == 0)
                path.Append(CultureInfo.InvariantCulture, $"M{x(point.Date):0.##} {y(point.Value):0.##}");
            else if (isStep)
                path.Append(CultureInfo.InvariantCulture, $"H{x(point.Date):0.##}V{y(point.Value):0.##}");
            else
                path.Append(CultureInfo.InvariantCulture, $"L{x(point.Date):0.##} {y(point.Value):0.##}");
        }

        return path.ToString();
    }

    private static (decimal Low, decimal High, decimal Step) NiceScale(decimal min, decimal max)
    {
        const int intervals = 4;
        var range = max > min ? max - min : Math.Max(Math.Abs(max) * 0.02m, 0.1m);
        var magnitude = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)(range / intervals))));
        var step = new[] { 1m, 2m, 5m, 10m }.Select(m => m * magnitude).First(s => s * intervals >= range);
        var low = Math.Floor(min / step) * step;
        var high = Math.Ceiling(max / step) * step;
        return low == high ? (low - step, high + step, step) : (low, high, step);
    }

    private static IEnumerable<(DateOnly Date, string Label)> DateTicks(DateOnly start, DateOnly end, ChartPeriod period)
    {
        if (period.Months <= 1)
        {
            var days = period.Months == 0 ? 2 : 7;
            for (var day = end; day >= start; day = day.AddDays(-days))
                yield return (day, day.ToString("d MMM", CultureInfo.InvariantCulture));
            yield break;
        }

        if (period.Months <= 12)
        {
            var (months, format) = period.Months <= 6 ? (1, "MMM") : (3, "MMM yyyy");
            for (var month = new DateOnly(start.Year, start.Month, 1); month <= end; month = month.AddMonths(1))
            {
                if (month >= start && (month.Month - 1) % months == 0)
                    yield return (month, month.ToString(format, CultureInfo.InvariantCulture));
            }

            yield break;
        }

        var every = end.Year - start.Year > 6 ? 2 : 1;
        for (var year = end.Year; year > start.Year; year -= every)
            yield return (new DateOnly(year, 1, 1), year.ToString(CultureInfo.InvariantCulture));
    }

    private static int TrimmedScale(decimal value)
    {
        var scale = 0;
        while (value != Math.Truncate(value))
        {
            value *= 10;
            scale++;
        }

        return scale;
    }
}
