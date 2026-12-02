using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>The health check tag of what must work before the server takes requests.</summary>
    public const string ReadinessTag = "ready";

    /// <summary>Each engine keeps its own migrations, generated from the same model.</summary>
    public const string PostgreSqlMigrationsAssembly = "ErgApp.Server.Migrations.PostgreSql";

    public const string SqlServerMigrationsAssembly = "ErgApp.Server.Migrations.SqlServer";

    /// <summary>The database, on the engine the configuration names; checked when the server starts and by the readiness probe.</summary>
    public static IServiceCollection AddServerPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.Section))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();

        services.AddDbContext<ErgAppDbContext>((provider, builder) =>
        {
            DatabaseOptions options = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            UseProvider(builder, options.Provider!.Value, options.EffectiveConnectionString());
            builder.AddInterceptors(provider.GetRequiredService<Push.NoticePushInterceptor>());
        });

        services.AddHealthChecks()
            .AddDbContextCheck<ErgAppDbContext>("database", HealthStatus.Unhealthy, [ReadinessTag]);

        return services;
    }

    internal static void UseProvider(DbContextOptionsBuilder builder, DatabaseProvider provider, string connectionString)
    {
        _ = provider switch
        {
            DatabaseProvider.PostgreSql => builder.UseNpgsql(connectionString, npgsql => npgsql
                .EnableRetryOnFailure()
                .MigrationsAssembly(PostgreSqlMigrationsAssembly)),
            DatabaseProvider.SqlServer => builder.UseSqlServer(connectionString, sqlServer => sqlServer
                .EnableRetryOnFailure()
                .MigrationsAssembly(SqlServerMigrationsAssembly)),
            DatabaseProvider.Sqlite => builder.UseSqlite(connectionString),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, "Unknown database provider."),
        };
    }
}
