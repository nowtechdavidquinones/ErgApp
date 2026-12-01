using System.Security.Cryptography;
using System.Text;

using ErgApp.Server.Application.Abstractions;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Security;

/// <summary>
/// Checks a password against Have I Been Pwned by k-anonymity: the service gets the first 5 characters of the SHA-1 and
/// answers with every leaked suffix; the comparison is done here. If the service cannot be reached, the password is not
/// refused for that.
/// </summary>
internal sealed partial class PwnedPasswordsClient(HttpClient http, IOptions<BreachedPasswordOptions> options, ILogger<PwnedPasswordsClient> logger)
    : IBreachedPasswords
{
    public async Task<bool> IsBreachedAsync(string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (!options.Value.Enabled)
        {
            return false;
        }

#pragma warning disable CA5350 // SHA-1 is what the service indexes by; it protects nothing here.
        string hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
#pragma warning restore CA5350
        string prefix = hash[..5];
        string suffix = hash[5..];
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, new Uri(options.Value.Endpoint, prefix));
            request.Headers.Add("Add-Padding", "true");
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            foreach (string line in body.Split('\n'))
            {
                int colon = line.IndexOf(':', StringComparison.Ordinal);
                if (colon == suffix.Length
                    && line.AsSpan(0, colon).Equals(suffix, StringComparison.OrdinalIgnoreCase)
                    && !line.AsSpan(colon + 1).Trim().SequenceEqual("0"))
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnavailable(logger, exception);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The leaked password check could not be reached; the password was not checked.")]
    private static partial void LogUnavailable(ILogger logger, Exception exception);
}
