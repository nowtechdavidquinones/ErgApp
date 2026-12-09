using System.Security.Cryptography;

using ErgApp.Server.Application.Platform;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Security;

/// <summary>
/// Secrets kept by the server (the copies' destination password, the Concept2 Logbook tokens), encrypted with AES-256-GCM and a key the server keeps in its key folder (made the
/// first time). Losing the key only means typing the destination's password again. Without a key folder (development)
/// the key lives only while the server runs.
/// </summary>
public sealed partial class KeyFileBackupSecrets : IBackupSecrets, Application.Concept2.ISecretProtector
{
    internal const string KeyFile = "backup-secrets.key";
    private const string Version = "v1:";
    private const int NonceLength = 12;
    private const int TagLength = 16;

    private readonly byte[] _key;

    public KeyFileBackupSecrets(IOptions<TokenOptions> options, ILogger<KeyFileBackupSecrets> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        string? directory = options.Value.KeyDirectory;
        if (string.IsNullOrWhiteSpace(directory))
        {
            _key = RandomNumberGenerator.GetBytes(32);
            LogTemporaryKey(logger);
            return;
        }

        string path = Path.Combine(directory, KeyFile);
        if (File.Exists(path) && Convert.FromBase64String(File.ReadAllText(path).Trim()) is { Length: 32 } kept)
        {
            _key = kept;
            return;
        }

        _key = RandomNumberGenerator.GetBytes(32);
        Directory.CreateDirectory(directory);
        File.WriteAllText(path, Convert.ToBase64String(_key));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    public string Protect(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        byte[] plain = System.Text.Encoding.UTF8.GetBytes(secret);
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceLength);
        byte[] cipher = new byte[plain.Length];
        byte[] tag = new byte[TagLength];
        using AesGcm aes = new(_key, TagLength);
        aes.Encrypt(nonce, plain, cipher, tag);
        return Version + Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    public string? Unprotect(string protectedSecret)
    {
        if (string.IsNullOrEmpty(protectedSecret) || !protectedSecret.StartsWith(Version, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            byte[] all = Convert.FromBase64String(protectedSecret[Version.Length..]);
            if (all.Length < NonceLength + TagLength)
            {
                return null;
            }

            byte[] plain = new byte[all.Length - NonceLength - TagLength];
            using AesGcm aes = new(_key, TagLength);
            aes.Decrypt(all.AsSpan(0, NonceLength), all.AsSpan(NonceLength + TagLength), all.AsSpan(NonceLength, TagLength), plain);
            return System.Text.Encoding.UTF8.GetString(plain);
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No key folder: the copies' destination password will have to be typed again after a restart.")]
    private static partial void LogTemporaryKey(ILogger logger);
}
