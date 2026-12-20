using AzureCinemaHub.Models;
using Microsoft.EntityFrameworkCore;

namespace AzureCinemaHub.Data;

public sealed class CinemaDb(DbContextOptions<CinemaDb> options) : DbContext(options)
{
    public DbSet<Movie> Movies => Set<Movie>();
    public DbSet<BlobCleanup> BlobCleanups => Set<BlobCleanup>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var movies = model.Entity<Movie>();
        movies.Property(x => x.Title).HasMaxLength(120).IsRequired().UseCollation("Ukrainian_100_CI_AS");
        movies.Property(x => x.Description).HasMaxLength(1500).IsRequired();
        movies.Property(x => x.BlobFileName).HasMaxLength(36).IsUnicode(false).IsRequired();
        movies.HasIndex(x => x.BlobFileName).IsUnique();
        movies.HasIndex(x => x.CreatedAt);

        var pending = model.Entity<BlobCleanup>();
        pending.HasKey(x => x.BlobFileName);
        pending.Property(x => x.BlobFileName).HasMaxLength(36).IsUnicode(false);
    }
}

public sealed class BlobCleanup
{
    public string BlobFileName { get; set; } = "";
    public DateTimeOffset QueuedAt { get; set; }
}
