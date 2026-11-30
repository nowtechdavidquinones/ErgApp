using ErgApp.Server.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Tests;

/// <summary>The same model on every engine: the configuration alone chooses it.</summary>
public sealed class DatabaseProviderTests
{
    [Theory]
    [InlineData(DatabaseProvider.PostgreSql, "Npgsql.EntityFrameworkCore.PostgreSQL")]
    [InlineData(DatabaseProvider.SqlServer, "Microsoft.EntityFrameworkCore.SqlServer")]
    [InlineData(DatabaseProvider.Sqlite, "Microsoft.EntityFrameworkCore.Sqlite")]
    public void UseProvider_PicksTheEngineTheConfigurationNames(DatabaseProvider provider, string expected)
    {
        DbContextOptionsBuilder<ErgAppDbContext> builder = new();

        PersistenceServiceCollectionExtensions.UseProvider(builder, provider, "Host=localhost;Database=ergapp");
        using ErgAppDbContext context = new(builder.Options);

        Assert.Equal(expected, context.Database.ProviderName);
    }
}
