namespace ErgApp.Application.Cloud;

/// <summary>
/// The address of a Thre3ways server as the athlete types it. Only HTTPS, so passwords and tokens never travel in the
/// clear; plain HTTP only to the phone itself or the Android emulator's host, for development.
/// </summary>
public static class CloudServerAddress
{
    private static readonly string[] s_developmentHosts = ["localhost", "127.0.0.1", "10.0.2.2"];

    public static bool TryParse(string? text, out Uri server)
    {
        server = null!;
        string trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return false;
        }

        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            trimmed = "https://" + trimmed;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? parsed)
            || parsed.UserInfo.Length > 0 || parsed.Query.Length > 0 || parsed.Fragment.Length > 0
            || !(parsed.Scheme == Uri.UriSchemeHttps
                || (parsed.Scheme == Uri.UriSchemeHttp && s_developmentHosts.Contains(parsed.Host, StringComparer.OrdinalIgnoreCase))))
        {
            return false;
        }

        string path = parsed.AbsolutePath.EndsWith('/') ? parsed.AbsolutePath : parsed.AbsolutePath + "/";
        server = new UriBuilder(parsed.Scheme, parsed.Host, parsed.Port, path).Uri;
        return true;
    }
}
