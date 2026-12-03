using FlightPriceTracker.Api.Services;
using Microsoft.Azure.Functions.Worker;

namespace FlightPriceTracker.Api.Functions;

public class DailyPriceCheckFunction(PriceCollector collector)
{
    // Schedule comes from the PriceCheckSchedule app setting (NCRONTAB, UTC).
    [Function("DailyPriceCheck")]
    public Task Run([TimerTrigger("%PriceCheckSchedule%")] TimerInfo timer, CancellationToken ct)
        => collector.CollectAllAsync(ct);
}
