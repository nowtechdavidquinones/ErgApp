namespace ErgApp.Server.Infrastructure.Security;

/// <summary>Argon2id settings; the defaults follow OWASP's minimum (19 MiB, 2 passes, 1 lane).</summary>
public sealed class PasswordHashingOptions
{
    public const string Section = "PasswordHashing";

    public int MemoryKiB { get; set; } = 19 * 1024;

    public int Iterations { get; set; } = 2;

    public int Parallelism { get; set; } = 1;
}
