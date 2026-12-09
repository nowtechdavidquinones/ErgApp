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

    /// <summary>
    /// Live sessions, per user, counted apart from everything else: an athlete sends a sample every second and the
    /// coach's control screen reads the session every second.
    /// </summary>
    public int LivePermitsPerMinute { get; set; } = 240;

    /// <summary>The box's screens, per address: each one reads its session every second, and a box may have a few on its wifi.</summary>
    public int ScreenRequestsPerMinute { get; set; } = 600;

    /// <summary>New screen codes, per address: a screen asks for one every few minutes.</summary>
    public int ScreenStartsPerMinute { get; set; } = 10;

    /// <summary>Screen codes typed by a coach, per user: enough for mistakes, too few to guess another box's screen.</summary>
    public int ScreenPairingsPerMinute { get; set; } = 10;

    /// <summary>Connecting the Concept2 Logbook (starting, and coming back from it), per address: a person does it once or twice.</summary>
    public int Concept2LinksPerMinute { get; set; } = 20;
}
