using FlightPriceTracker.Api.Data;
using FlightPriceTracker.Api.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlightPriceTracker.Api.Services;

public class PriceCollector(AppDbContext db, IFlightPriceProvider provider, ILogger<PriceCollector> log)
{
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    public async Task CollectAllAsync(CancellationToken ct)
    {
        var paths = await db.FlightPaths
            .Where(p => p.DepartureDate >= Today)
            .ToListAsync(ct);

        log.LogInformation("Checking prices for {Count} flight paths", paths.Count);
        foreach (var path in paths)
        {
            try
            {
                await CollectAsync(path, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Price check failed for path {Id} {Origin}-{Destination}", path.Id, path.Origin, path.Destination);
            }
        }
    }

    public async Task CollectAsync(FlightPath path, CancellationToken ct)
    {
        var quote = await provider.GetLowestPriceAsync(path, ct);
        if (quote is null)
        {
            log.LogWarning("No fares found for path {Id}", path.Id);
            return;
        }

        var today = Today;
        var snapshot = await db.PriceSnapshots
            .SingleOrDefaultAsync(s => s.FlightPathId == path.Id && s.CheckedOn == today, ct);

        if (snapshot is null)
        {
            db.PriceSnapshots.Add(new PriceSnapshot
            {
                FlightPathId = path.Id,
                CheckedOn = today,
                LowestPrice = quote.Price,
                Currency = quote.Currency,
                Airline = quote.Airline,
            });
        }
        else if (quote.Price <= snapshot.LowestPrice)
        {
            snapshot.LowestPrice = quote.Price;
            snapshot.Currency = quote.Currency;
            snapshot.Airline = quote.Airline;
            snapshot.CheckedUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
    }
}
