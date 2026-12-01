using ErgApp.Server.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ErgApp.Server.Migrations.PostgreSql;

/// <summary>Lets `dotnet ef migrations add` build the model for this engine without a real database.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<ErgAppDbContext>
{
    public ErgAppDbContext CreateDbContext(string[] args)
    {
        DbContextOptionsBuilder<ErgAppDbContext> builder = new();
        PersistenceServiceCollectionExtensions.UseProvider(builder, DatabaseProvider.PostgreSql, "Host=localhost;Database=ergapp");
        return new ErgAppDbContext(builder.Options);
    }
}
