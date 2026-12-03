using FlightPriceTracker.Api.Data;

namespace FlightPriceTracker.Api.Providers;

/// <summary>Deterministic-ish random prices for local development when no SerpApiKey is set.</summary>
public class FakeFlightPriceProvider : IFlightPriceProvider
{
    private static readonly string[] Airlines = ["Alaska", "Delta", "United", "American", "Southwest", "JetBlue"];

    public Task<PriceQuote?> GetLowestPriceAsync(FlightPath path, CancellationToken ct)
    {
        var rng = new Random(HashCode.Combine(path.Id, DateTime.UtcNow.DayOfYear));
        var price = 150 + rng.Next(0, 350) + path.Origin[0];
        return Task.FromResult<PriceQuote?>(new PriceQuote(price, "USD", Airlines[rng.Next(Airlines.Length)]));
    }
}
