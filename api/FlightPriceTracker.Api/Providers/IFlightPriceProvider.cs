using FlightPriceTracker.Api.Data;

namespace FlightPriceTracker.Api.Providers;

public record PriceQuote(decimal Price, string Currency, string Airline);

public interface IFlightPriceProvider
{
    /// <summary>Returns the lowest available fare for the path, or null if none found.</summary>
    Task<PriceQuote?> GetLowestPriceAsync(FlightPath path, CancellationToken ct);
}
