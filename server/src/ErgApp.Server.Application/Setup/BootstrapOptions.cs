namespace ErgApp.Server.Application.Setup;

/// <summary>
/// What every installation creates on its first start, from its own configuration (appsettings, environment variables,
/// command line or secret files). Nothing here has a default: an installation that sets nothing creates nothing, so no
/// two installations share an account or a password.
/// </summary>
public sealed class BootstrapOptions
{
    public const string Section = "Bootstrap";

    public BootstrapAccount PlatformAdmin { get; set; } = new();

    public BootstrapBox Box { get; set; } = new();
}

public sealed class BootstrapAccount
{
    public string? Email { get; set; }

    public string? Name { get; set; }

    /// <summary>Better as <see cref="PasswordFile"/>; without either, a temporary one is generated and shown once.</summary>
    public string? Password { get; set; }

    public string? PasswordFile { get; set; }
}

public sealed class BootstrapBox
{
    /// <summary>Created only while the database has no box at all, so renaming or deleting it later does not bring it back.</summary>
    public string? Name { get; set; }

    public BootstrapAccount Admin { get; set; } = new();
}
