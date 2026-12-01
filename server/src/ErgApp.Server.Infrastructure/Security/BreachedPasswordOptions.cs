namespace ErgApp.Server.Infrastructure.Security;

public sealed class BreachedPasswordOptions
{
    public const string Section = "BreachedPasswords";

    /// <summary>Ask Have I Been Pwned whether a new password has leaked. Only the first 5 characters of its SHA-1 leave the server.</summary>
    public bool Enabled { get; set; } = true;

    public Uri Endpoint { get; set; } = new("https://api.pwnedpasswords.com/range/");
}
