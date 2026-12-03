using System.Globalization;
using System.Text.Json;
using FlightPriceTracker.Api.Data;
using Microsoft.Extensions.Configuration;

namespace FlightPriceTracker.Api.Providers;

/// <summary>Google Flights results via SerpApi (https://serpapi.com/google-flights-api).</summary>
public class SerpApiFlightPriceProvider(HttpClient http, IConfiguration config) : IFlightPriceProvider
{
    public async Task<PriceQuote?> GetLowestPriceAsync(FlightPath path, CancellationToken ct)
    {
        var currency = config["Currency"] ?? "USD";
        var query = new Dictionary<string, string>
        {
            ["engine"] = "google_flights",
            ["departure_id"] = path.Origin,
            ["arrival_id"] = path.Destination,
            ["outbound_date"] = path.DepartureDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["type"] = path.ReturnDate is null ? "2" : "1",
            ["adults"] = path.Adults.ToString(CultureInfo.InvariantCulture),
            ["currency"] = currency,
            ["hl"] = "en",
            ["api_key"] = config["SerpApiKey"]!,
        };
        if (path.ReturnDate is { } ret)
            query["return_date"] = ret.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var url = "https://serpapi.com/search.json?" +
            string.Join("&", query.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value)}"));

        using var res = await http.GetAsync(url, ct);
        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var err))
            throw new HttpRequestException($"SerpApi error: {err.GetString()}");
        res.EnsureSuccessStatusCode();

        PriceQuote? best = null;
        foreach (var section in new[] { "best_flights", "other_flights" })
        {
            if (!root.TryGetProperty(section, out var options)) continue;
            foreach (var option in options.EnumerateArray())
            {
                if (!option.TryGetProperty("price", out var p) || !p.TryGetDecimal(out var price)) continue;
                if (best is not null && price >= best.Price) continue;

                var airlines = option.GetProperty("flights").EnumerateArray()
                    .Select(f => f.TryGetProperty("airline", out var a) ? a.GetString() : null)
                    .Where(a => !string.IsNullOrWhiteSpace(a))
                    .Distinct();
                best = new PriceQuote(price, currency, string.Join(" / ", airlines));
            }
        }
        return best;
    }
}
