using Microsoft.EntityFrameworkCore;

namespace FlightPriceTracker.Api.Data;

public class FlightPath
{
    public int Id { get; set; }
    public required string UserId { get; set; }
    public required string Origin { get; set; }
    public required string Destination { get; set; }
    public DateOnly DepartureDate { get; set; }
    public DateOnly? ReturnDate { get; set; }
    public int Adults { get; set; } = 1;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public List<PriceSnapshot> Snapshots { get; set; } = [];
}

public class PriceSnapshot
{
    public long Id { get; set; }
    public int FlightPathId { get; set; }
    public DateOnly CheckedOn { get; set; }
    public decimal LowestPrice { get; set; }
    public required string Currency { get; set; }
    public required string Airline { get; set; }
    public DateTime CheckedUtc { get; set; } = DateTime.UtcNow;
}

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<FlightPath> FlightPaths => Set<FlightPath>();
    public DbSet<PriceSnapshot> PriceSnapshots => Set<PriceSnapshot>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<FlightPath>(e =>
        {
            e.Property(p => p.UserId).HasMaxLength(128);
            e.Property(p => p.Origin).HasMaxLength(3).IsFixedLength();
            e.Property(p => p.Destination).HasMaxLength(3).IsFixedLength();
            e.HasIndex(p => p.UserId);
            e.HasMany(p => p.Snapshots)
                .WithOne()
                .HasForeignKey(s => s.FlightPathId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PriceSnapshot>(e =>
        {
            e.Property(s => s.LowestPrice).HasPrecision(10, 2);
            e.Property(s => s.Currency).HasMaxLength(3);
            e.Property(s => s.Airline).HasMaxLength(200);
            e.HasIndex(s => new { s.FlightPathId, s.CheckedOn }).IsUnique();
        });
    }
}
