namespace ErgApp.Server.Infrastructure.Persistence;

/// <summary>Which database to use and how to reach it. The connection string comes from the environment or a secret store, never from the repository.</summary>
public sealed class DatabaseOptions
{
    public const string Section = "Database";

    public DatabaseProvider? Provider { get; set; }

    public string? ConnectionString { get; set; }
}
