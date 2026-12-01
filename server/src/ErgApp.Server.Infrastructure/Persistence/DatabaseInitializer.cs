using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Persistence;

/// <summary>Brings the database up to date when the server starts: migrations on PostgreSQL and SQL Server, the model as it is on a development SQLite file.</summary>
public static partial class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        DatabaseOptions options = scope.ServiceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        if (!options.ApplyMigrationsOnStartup)
        {
            return;
        }

        ErgAppDbContext database = scope.ServiceProvider.GetRequiredService<ErgAppDbContext>();
        ILogger logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseInitializer));
        if (options.Provider == DatabaseProvider.Sqlite)
        {
            await database.Database.EnsureCreatedAsync(cancellationToken);
            return;
        }

        IReadOnlyList<string> pending = [.. await database.Database.GetPendingMigrationsAsync(cancellationToken)];
        if (pending.Count > 0)
        {
            LogMigrating(logger, pending.Count, pending);
            await database.Database.MigrateAsync(cancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying {Count} database migrations: {Migrations}.")]
    private static partial void LogMigrating(ILogger logger, int count, IReadOnlyList<string> migrations);
}
