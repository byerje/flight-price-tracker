using FlightPriceTracker.Api.Auth;
using FlightPriceTracker.Api.Data;
using FlightPriceTracker.Api.Providers;
using FlightPriceTracker.Api.Services;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

// HttpClient logs full URLs, which would include the SerpApi key.
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);

var connectionString = builder.Configuration["SqlConnectionString"]
    ?? throw new InvalidOperationException("SqlConnectionString is not configured.");

// Retries cover the Azure SQL serverless auto-resume delay.
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connectionString,
    sql => sql.EnableRetryOnFailure(maxRetryCount: 6, maxRetryDelay: TimeSpan.FromSeconds(20), errorNumbersToAdd: null)));

builder.Services.AddSingleton<TokenValidator>();
builder.Services.AddScoped<PriceCollector>();

if (string.IsNullOrWhiteSpace(builder.Configuration["SerpApiKey"]))
    builder.Services.AddSingleton<IFlightPriceProvider, FakeFlightPriceProvider>();
else
    builder.Services.AddHttpClient<IFlightPriceProvider, SerpApiFlightPriceProvider>(c => c.Timeout = TimeSpan.FromSeconds(60));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreatedAsync();
}

app.Run();
