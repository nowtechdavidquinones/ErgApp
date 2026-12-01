namespace ErgApp.Server.Api.Hosting;

/// <summary>How many requests per minute a user (or an address, before signing in) may make before being told to wait.</summary>
public sealed class RequestLimitOptions
{
    public const string Section = "RequestLimits";

    public int PermitsPerMinute { get; set; } = 120;

    /// <summary>Signing in, registering and anything that asks for a password, per address: much stricter.</summary>
    public int CredentialAttemptsPerMinute { get; set; } = 10;

    public int RefreshesPerMinute { get; set; } = 30;
}
