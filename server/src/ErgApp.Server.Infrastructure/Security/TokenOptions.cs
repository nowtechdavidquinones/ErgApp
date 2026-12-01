namespace ErgApp.Server.Infrastructure.Security;

/// <summary>
/// How access tokens are signed. The first key signs; every key listed still validates, so a key is rotated by putting
/// the new one first and removing the old one when its tokens have expired. Removing all of them ends every session of
/// every user at once.
/// </summary>
public sealed class TokenOptions
{
    public const string Section = "Tokens";

    public string Issuer { get; set; } = "thre3ways";

    public string Audience { get; set; } = "thre3ways-app";

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);

    public IList<SigningKeyOptions> SigningKeys { get; } = [];

    /// <summary>
    /// Without <see cref="SigningKeys"/>, a folder only the server can read (a Docker volume) where it keeps its own key:
    /// made on the first start, reused on every other. Nobody has to create or paste a key.
    /// </summary>
    public string? KeyDirectory { get; set; }
}

public sealed class SigningKeyOptions
{
    public string KeyId { get; set; } = string.Empty;

    /// <summary>An ECDSA P-256 private key in PEM; it comes from a secret store, never from the repository.</summary>
    public string PrivateKeyPem { get; set; } = string.Empty;

    /// <summary>Or the path of a file holding it (a Docker secret, a systemd credential), readable only by the server.</summary>
    public string PrivateKeyPemFile { get; set; } = string.Empty;
}
