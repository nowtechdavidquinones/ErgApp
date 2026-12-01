using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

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

    /// <summary>
    /// SQLite (development and tests only) cannot compare or sort dates with an offset; there they are stored as
    /// numbers that sort like the dates. PostgreSQL and SQL Server keep their own date types.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        if (Database.IsSqlite())
        {
            configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
            configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        }
    }
}
