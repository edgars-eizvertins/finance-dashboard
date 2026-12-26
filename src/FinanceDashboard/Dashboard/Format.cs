using System.Globalization;

namespace FinanceDashboard.Dashboard;

/// <summary>One place for how values, changes and dates are written on the page.</summary>
public static class Format
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static string Value(SeriesDefinition series, decimal value, string unit) => series.Kind switch
    {
        ValueKind.Percent => Number(series, value) + "%",
        ValueKind.Price => $"{Number(series, value)} {unit}",
        _ => Number(series, value),
    };

    public static string Number(SeriesDefinition series, decimal value) => value.ToString(series.Kind switch
    {
        ValueKind.Percent when series.IsMonthly => "0.000",
        ValueKind.ExchangeRate => "0.0000",
        ValueKind.Price => "#,0.00",
        _ => "0.00",
    }, Culture);

    /// <summary>Rates change by percentage points, everything else by percent.</summary>
    public static string Change(SeriesDefinition series, decimal from, decimal to)
    {
        if (series.Kind == ValueKind.Percent)
            return Signed(to - from, series.IsMonthly ? "0.000" : "0.00") + " pp";
        return from == 0 ? "n/a" : Signed((to / from - 1) * 100, "0.0") + "%";
    }

    public static string Date(DateOnly date) => date.ToString("d MMM yyyy", Culture);

    public static string ShortDate(DateOnly date) => date.ToString("d MMM", Culture);

    public static string Period(SeriesDefinition series, DateOnly date) =>
        series.IsMonthly ? date.ToString("MMM yyyy", Culture) : Date(date);

    public static string Time(DateTimeOffset time) => time.ToString("d MMM yyyy, HH:mm", Culture);

    private static string Signed(decimal value, string format)
    {
        var text = Math.Abs(value).ToString(format, Culture);
        if (text.All(c => c is '0' or '.'))
            return text;
        return (value > 0 ? "+" : "−") + text;
    }
}
