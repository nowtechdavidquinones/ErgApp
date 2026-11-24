namespace ErgApp.Infrastructure.Persistence;

public sealed record SqliteDatabaseOptions
{
    public SqliteDatabaseOptions(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        DatabasePath = databasePath;
    }

    public string DatabasePath { get; }
}
