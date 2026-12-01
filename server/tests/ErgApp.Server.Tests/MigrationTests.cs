using ErgApp.Server.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Tests;

/// <summary>Each engine's migrations describe exactly today's model: a change to the model without its migrations fails here.</summary>
public sealed class MigrationTests
{
    [Theory]
    [InlineData(DatabaseProvider.PostgreSql, "Host=localhost;Database=ergapp")]
    [InlineData(DatabaseProvider.SqlServer, "Server=localhost;Database=ergapp;Trusted_Connection=True")]
    public void TheMigrations_MatchTheModel(DatabaseProvider provider, string connectionString)
    {
        DbContextOptionsBuilder<ErgAppDbContext> builder = new();
        PersistenceServiceCollectionExtensions.UseProvider(builder, provider, connectionString);
        using ErgAppDbContext context = new(builder.Options);

        Assert.NotEmpty(context.Database.GetMigrations());
        Assert.False(context.Database.HasPendingModelChanges());
    }
}
