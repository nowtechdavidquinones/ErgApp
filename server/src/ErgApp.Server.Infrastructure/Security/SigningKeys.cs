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
            if (string.IsNullOrWhiteSpace(configured.KeyId) || string.IsNullOrWhiteSpace(configured.PrivateKeyPem))
            {
                throw new InvalidOperationException($"Every {TokenOptions.Section}:SigningKeys entry needs a KeyId and a PrivateKeyPem.");
            }

            ECDsa algorithm = ECDsa.Create();
            _algorithms.Add(algorithm);
            algorithm.ImportFromPem(configured.PrivateKeyPem);
            if (algorithm.KeySize != 256)
            {
                throw new InvalidOperationException($"Signing key {configured.KeyId} must be an ECDSA P-256 key.");
            }

            keys.Add(new ECDsaSecurityKey(algorithm) { KeyId = configured.KeyId });
        }

        if (keys.Count == 0)
        {
            if (!allowTemporaryKey)
            {
                throw new InvalidOperationException($"No token signing key: set {TokenOptions.Section}:SigningKeys in a secret store or the environment.");
            }

            ECDsa temporary = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            _algorithms.Add(temporary);
            keys.Add(new ECDsaSecurityKey(temporary) { KeyId = "temporary" });
            LogTemporaryKey(logger);
        }

        ValidationKeys = keys;
        Signing = new SigningCredentials(keys[0], SecurityAlgorithms.EcdsaSha256);
    }

    public SigningCredentials Signing { get; }

    public IReadOnlyList<SecurityKey> ValidationKeys { get; }

    public void Dispose()
    {
        foreach (ECDsa algorithm in _algorithms)
        {
            algorithm.Dispose();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No token signing key configured: using a temporary one. Tokens stop working when the server restarts. Development only.")]
    private static partial void LogTemporaryKey(ILogger logger);
}
