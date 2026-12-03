using System.Reflection;

namespace ErgApp.Server.Api.Hosting;

/// <summary>
/// Which build of the server is running: its version and, in an image built by CI, the commit it came from
/// (<c>1.0.0 (15d2606)</c>), so a look at its log says whether a redeploy took the new image.
/// </summary>
internal static class ServerVersion
{
    private const int ShortRevision = 7;

    public static string Current { get; } = Describe(typeof(ServerVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>The informational version as people read it: <c>1.0.0+15d2606f…</c> becomes <c>1.0.0 (15d2606)</c>.</summary>
    public static string Describe(string? informational)
    {
        if (string.IsNullOrWhiteSpace(informational))
        {
            return "?";
        }

        int plus = informational.IndexOf('+', StringComparison.Ordinal);
        if (plus < 0)
        {
            return informational;
        }

        string revision = informational[(plus + 1)..];
        return revision.Length == 0 ? informational[..plus] : $"{informational[..plus]} ({revision[..Math.Min(ShortRevision, revision.Length)]})";
    }
}
