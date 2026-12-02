namespace ErgApp.Server.Api.Hosting;

/// <summary>How many requests per minute a user (or an address, before signing in) may make before being told to wait.</summary>
public sealed class RequestLimitOptions
{
    public const string Section = "RequestLimits";

    public int PermitsPerMinute { get; set; } = 120;

    /// <summary>
    /// Signing in, registering and anything that asks for a password, per address: much stricter. A whole class on the
    /// box's wifi shares one address, so it allows a class signing in at once; guessing one account's password is
    /// stopped by its own lockout.
    /// </summary>
    public int CredentialAttemptsPerMinute { get; set; } = 60;

    /// <summary>Renewing sessions, per address: every phone on the box's wifi renews every few minutes.</summary>
    public int RefreshesPerMinute { get; set; } = 300;
}
