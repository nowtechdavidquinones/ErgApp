using System.Security.Cryptography;
using System.Text;

using ErgApp.Server.Application.Platform;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Api.Security;

/// <summary>
/// Who may use the copies' internal routes: only a request that arrived on the stack's internal port and carries the
/// token the stack wrote to its file, compared in constant time. No port, no file or a short token means nobody.
/// </summary>
internal sealed class BackupGate(IOptions<BackupOptions> options)
{
    private const int ShortestToken = 32;

    public async Task<bool> LetsInAsync(int localPort, string? sentToken, CancellationToken cancellationToken)
    {
        BackupOptions settings = options.Value;
        if (settings.InternalPort <= 0 || localPort != settings.InternalPort
            || string.IsNullOrWhiteSpace(settings.TokenFile) || !File.Exists(settings.TokenFile))
        {
            return false;
        }

        byte[] expected = Encoding.UTF8.GetBytes((await File.ReadAllTextAsync(settings.TokenFile, cancellationToken)).Trim());
        byte[] sent = Encoding.UTF8.GetBytes(sentToken ?? string.Empty);
        return expected.Length >= ShortestToken && CryptographicOperations.FixedTimeEquals(expected, sent);
    }
}
