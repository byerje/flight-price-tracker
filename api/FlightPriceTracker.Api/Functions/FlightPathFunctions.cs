using System.Text.RegularExpressions;
using FlightPriceTracker.Api.Auth;
using FlightPriceTracker.Api.Data;
using FlightPriceTracker.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlightPriceTracker.Api.Functions;

public partial class FlightPathFunctions(
    AppDbContext db, TokenValidator auth, PriceCollector collector, ILogger<FlightPathFunctions> log)
{
    public const int MaxPathsPerUser = 5;

    public record CreatePathRequest(string Origin, string Destination, DateOnly DepartureDate, DateOnly? ReturnDate, int Adults = 1);
    public record SnapshotDto(DateOnly CheckedOn, decimal LowestPrice, string Currency, string Airline);
    public record PathDto(int Id, string Origin, string Destination, DateOnly DepartureDate, DateOnly? ReturnDate, int Adults, List<SnapshotDto> Prices);

    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex IataCode();

    [Function("GetPaths")]
    public async Task<IActionResult> GetPaths(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "paths")] HttpRequest req, CancellationToken ct)
    {
        var user = await auth.ValidateAsync(req);
        if (user is null) return new UnauthorizedResult();

        var days = int.TryParse(req.Query["days"], out var d) ? Math.Clamp(d, 1, 90) : 21;
        var since = PriceCollector.Today.AddDays(-days);

        var paths = await db.FlightPaths
            .Where(p => p.UserId == user.Id)
            .OrderBy(p => p.DepartureDate)
            .Select(p => new PathDto(p.Id, p.Origin, p.Destination, p.DepartureDate, p.ReturnDate, p.Adults,
                p.Snapshots.Where(s => s.CheckedOn >= since)
                    .OrderBy(s => s.CheckedOn)
                    .Select(s => new SnapshotDto(s.CheckedOn, s.LowestPrice, s.Currency, s.Airline))
                    .ToList()))
            .ToListAsync(ct);

        return new OkObjectResult(paths);
    }

    [Function("CreatePath")]
    public async Task<IActionResult> CreatePath(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "paths")] HttpRequest req, CancellationToken ct)
    {
        var user = await auth.ValidateAsync(req);
        if (user is null) return new UnauthorizedResult();

        CreatePathRequest? body;
        try { body = await req.ReadFromJsonAsync<CreatePathRequest>(ct); }
        catch (System.Text.Json.JsonException) { return new BadRequestObjectResult("Invalid request body."); }
        if (body is null) return new BadRequestObjectResult("Invalid request body.");

        var origin = body.Origin?.Trim().ToUpperInvariant() ?? "";
        var destination = body.Destination?.Trim().ToUpperInvariant() ?? "";
        if (!IataCode().IsMatch(origin) || !IataCode().IsMatch(destination))
            return new BadRequestObjectResult("Origin and destination must be 3-letter airport codes (e.g. SEA).");
        if (origin == destination)
            return new BadRequestObjectResult("Origin and destination must differ.");
        if (body.DepartureDate < PriceCollector.Today)
            return new BadRequestObjectResult("Departure date must be today or later.");
        if (body.ReturnDate is { } r && r < body.DepartureDate)
            return new BadRequestObjectResult("Return date must be on or after the departure date.");
        if (body.Adults is < 1 or > 9)
            return new BadRequestObjectResult("Adults must be between 1 and 9.");

        if (await db.FlightPaths.CountAsync(p => p.UserId == user.Id, ct) >= MaxPathsPerUser)
            return new BadRequestObjectResult($"You can track at most {MaxPathsPerUser} flight paths.");

        var path = new FlightPath
        {
            UserId = user.Id,
            Origin = origin,
            Destination = destination,
            DepartureDate = body.DepartureDate,
            ReturnDate = body.ReturnDate,
            Adults = body.Adults,
        };
        db.FlightPaths.Add(path);
        await db.SaveChangesAsync(ct);

        // Grab a first data point now so the user doesn't wait until tomorrow morning.
        try { await collector.CollectAsync(path, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Initial price check failed for path {Id}", path.Id);
        }

        return new StatusCodeResult(StatusCodes.Status201Created);
    }

    [Function("DeletePath")]
    public async Task<IActionResult> DeletePath(
        [HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "paths/{id:int}")] HttpRequest req, int id, CancellationToken ct)
    {
        var user = await auth.ValidateAsync(req);
        if (user is null) return new UnauthorizedResult();

        // Snapshots are removed by the cascade delete.
        var deleted = await db.FlightPaths
            .Where(p => p.Id == id && p.UserId == user.Id)
            .ExecuteDeleteAsync(ct);

        return deleted == 0 ? new NotFoundResult() : new NoContentResult();
    }
}
