using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

/// <summary>
/// The server's data. Each table is described by its own configuration class in this assembly, written only with what
/// every supported engine understands, so the same model runs on PostgreSQL, SQL Server or SQLite.
/// </summary>
public sealed class ErgAppDbContext(DbContextOptions<ErgAppDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ErgAppDbContext).Assembly);
    }
}
