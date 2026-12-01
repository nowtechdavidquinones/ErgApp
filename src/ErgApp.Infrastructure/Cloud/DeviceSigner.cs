using System.Security.Cryptography;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>
/// The phone's own key pair (ECDSA P-256), made the first time it is needed and kept in the phone's secure storage; the
/// private key never leaves it. The server gets the public key once per session and from then on the results come
/// signed, so a result sent with the session's token from anywhere else is flagged.
/// </summary>
public sealed class DeviceSigner(ISecretStore secrets) : IDisposable
{
    private const string KeyName = "thre3ways.device-key";
    private const string RegisteredName = "thre3ways.device-key.session";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ECDsa? _key;

    public async Task<string> PublicKeyAsync()
    {
        ECDsa key = await KeyAsync();
        return Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    }

    public async Task<string> SignAsync(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        ECDsa key = await KeyAsync();
        return Convert.ToBase64String(key.SignData(content, HashAlgorithmName.SHA256));
    }

    /// <summary>The session the server already has this phone's key for.</summary>
    public async Task<bool> IsRegisteredForAsync(Guid sessionId)
        => string.Equals(await secrets.GetAsync(RegisteredName), sessionId.ToString("D"), StringComparison.Ordinal);

    public Task RegisteredForAsync(Guid sessionId) => secrets.SetAsync(RegisteredName, sessionId.ToString("D"));

    public void Dispose()
    {
        _key?.Dispose();
        _gate.Dispose();
    }

    private async Task<ECDsa> KeyAsync()
    {
        if (_key is not null)
        {
            return _key;
        }

        await _gate.WaitAsync();
        try
        {
            if (_key is not null)
            {
                return _key;
            }

            ECDsa key = await LoadAsync() ?? await CreateAsync();
            _key = key;
            return key;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ECDsa?> LoadAsync()
    {
        string[] parts = (await secrets.GetAsync(KeyName))?.Split('.') ?? [];
        if (parts.Length != 3)
        {
            return null;
        }

        try
        {
            ECParameters parameters = new()
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = Convert.FromBase64String(parts[0]), Y = Convert.FromBase64String(parts[1]) },
                D = Convert.FromBase64String(parts[2]),
            };
            return ECDsa.Create(parameters);
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            // A key that cannot be read is replaced: the next session registers the new one.
            return null;
        }
    }

    private async Task<ECDsa> CreateAsync()
    {
        ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        ECParameters parameters = key.ExportParameters(includePrivateParameters: true);
        await secrets.SetAsync(KeyName, $"{Convert.ToBase64String(parameters.Q.X!)}.{Convert.ToBase64String(parameters.Q.Y!)}.{Convert.ToBase64String(parameters.D!)}");
        secrets.Remove(RegisteredName);
        return key;
    }
}
