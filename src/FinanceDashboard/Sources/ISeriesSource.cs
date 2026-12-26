namespace FinanceDashboard.Sources;

public readonly record struct Observation(DateOnly Date, decimal Value);

/// <param name="Unit">A currency code for prices, "%" for rates.</param>
/// <param name="Observations">Oldest first, never empty.</param>
public sealed record FetchedSeries(string Unit, IReadOnlyList<Observation> Observations);

/// <summary>
/// Fetches a whole series in one request. An implementation throws when it cannot read the
/// answer; the caller then keeps what is stored. It must never fill a gap with a made-up value.
/// </summary>
public interface ISeriesSource
{
    SeriesSource Kind { get; }

    Task<FetchedSeries> FetchAsync(string sourceKey, CancellationToken cancellationToken);
}
