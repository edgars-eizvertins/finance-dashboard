using Microsoft.Extensions.Options;

namespace FinanceDashboard;

/// <summary>The current time in the configured time zone.</summary>
public sealed class LocalClock(TimeProvider time, IOptions<DashboardOptions> options)
{
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);

    public DateTimeOffset Now => ToLocal(time.GetUtcNow());

    public DateOnly Today => DateOnly.FromDateTime(Now.DateTime);

    public DateTimeOffset ToLocal(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, _zone);

    public DateTimeOffset AtLocal(DateOnly date, TimeOnly timeOfDay)
    {
        var local = date.ToDateTime(timeOfDay);
        return new DateTimeOffset(local, _zone.GetUtcOffset(local));
    }
}
