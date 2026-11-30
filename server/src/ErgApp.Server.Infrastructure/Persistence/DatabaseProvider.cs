namespace ErgApp.Server.Infrastructure.Persistence;

/// <summary>The database engines the server runs on. Nothing else in the server knows which one is in use.</summary>
public enum DatabaseProvider
{
    PostgreSql,
    SqlServer,

    /// <summary>A file on the developer's machine; not for a real server.</summary>
    Sqlite,
}
