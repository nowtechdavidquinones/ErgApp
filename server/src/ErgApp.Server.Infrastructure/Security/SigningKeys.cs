using System.Security.Cryptography;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ErgApp.Server.Infrastructure.Security;

/// <summary>The keys that sign and validate access tokens, loaded once (ES256, P-256).</summary>
public sealed partial class SigningKeys : IDisposable
{
    private readonly List<ECDsa> _algorithms = [];

    public SigningKeys(IOptions<TokenOptions> options, bool allowTemporaryKey, ILogger<SigningKeys> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<SecurityKey> keys = [];
        foreach (SigningKeyOptions configured in options.Value.SigningKeys)
        {
            string pem = !string.IsNullOrWhiteSpace(configured.PrivateKeyPem) || string.IsNullOrWhiteSpace(configured.PrivateKeyPemFile)
                ? configured.PrivateKeyPem
                : File.ReadAllText(configured.PrivateKeyPemFile);
            if (string.IsNullOrWhiteSpace(configured.KeyId) || string.IsNullOrWhiteSpace(pem))
            {
                throw new InvalidOperationException($"Every {TokenOptions.Section}:SigningKeys entry needs a KeyId and a PrivateKeyPem or PrivateKeyPemFile.");
            }

            ECDsa algorithm = ECDsa.Create();
            _algorithms.Add(algorithm);
            algorithm.ImportFromPem(pem);
            if (algorithm.KeySize != 256)
            {
                throw new InvalidOperationException($"Signing key {configured.KeyId} must be an ECDSA P-256 key.");
            }

            keys.Add(Key(algorithm, configured.KeyId));
        }

        if (keys.Count == 0 && !string.IsNullOrWhiteSpace(options.Value.KeyDirectory))
        {
            ECDsa own = KeptKey(options.Value.KeyDirectory, logger);
            _algorithms.Add(own);
            keys.Add(Key(own, KeptKeyId));
        }

        if (keys.Count == 0)
        {
            if (!allowTemporaryKey)
            {
                throw new InvalidOperationException($"No token signing key: set {TokenOptions.Section}:SigningKeys in a secret store or the environment, or {TokenOptions.Section}:KeyDirectory for the server to keep its own.");
            }

            ECDsa temporary = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            _algorithms.Add(temporary);
            keys.Add(Key(temporary, "temporary"));
            LogTemporaryKey(logger);
        }

        ValidationKeys = keys;
        Signing = new SigningCredentials(keys[0], SecurityAlgorithms.EcdsaSha256);
    }

    internal const string KeptKeyFile = "token-key.pem";

    private const string KeptKeyId = "kept-1";

    public SigningCredentials Signing { get; }

    public IReadOnlyList<SecurityKey> ValidationKeys { get; }

    /// <summary>
    /// The library would otherwise cache a signer per key id for the whole process, and keep using it after these keys
    /// are disposed or replaced by others with the same id.
    /// </summary>
    private static ECDsaSecurityKey Key(ECDsa algorithm, string keyId) => new(algorithm)
    {
        KeyId = keyId,
        CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false },
    };

    /// <summary>The server's own key in its folder, made the first time with access for the server's user only.</summary>
    private static ECDsa KeptKey(string directory, ILogger logger)
    {
        string path = Path.Combine(directory, KeptKeyFile);
        ECDsa algorithm = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (File.Exists(path))
        {
            algorithm.ImportFromPem(File.ReadAllText(path));
            return algorithm.KeySize == 256 ? algorithm : throw new InvalidOperationException($"{path} must hold an ECDSA P-256 key.");
        }

        Directory.CreateDirectory(directory);
        FileStreamOptions create = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            create.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (StreamWriter writer = new(path, create))
        {
            writer.Write(algorithm.ExportECPrivateKeyPem());
        }

        LogKeyCreated(logger, path);
        return algorithm;
    }

    public void Dispose()
    {
        foreach (ECDsa algorithm in _algorithms)
        {
            algorithm.Dispose();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Created the server's own token signing key in {Path}; it is reused from now on.")]
    private static partial void LogKeyCreated(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No token signing key configured: using a temporary one. Tokens stop working when the server restarts. Development only.")]
    private static partial void LogTemporaryKey(ILogger logger);
}
