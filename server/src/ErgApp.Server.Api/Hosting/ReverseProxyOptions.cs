using System.Net;

using Microsoft.AspNetCore.HttpOverrides;

namespace ErgApp.Server.Api.Hosting;

/// <summary>
/// The proxies in front of the server that end HTTPS (nginx, IIS, Caddy, Traefik, Cloudflare). Only their addresses are
/// trusted to say who the real client is; anybody else claiming it is ignored.
/// </summary>
public sealed class ReverseProxyOptions
{
    public const string Section = "ReverseProxy";

    /// <summary>Single addresses of trusted proxies, such as <c>10.0.0.5</c>.</summary>
    public IList<string> KnownProxies { get; } = [];

    /// <summary>
    /// Whole networks of trusted proxies in CIDR form, such as the Docker network Traefik shares with the server
    /// (<c>172.18.0.0/16</c>), whose addresses change when containers restart. An entry may hold several separated by
    /// commas or spaces, so a whole list (Cloudflare's ranges) fits in one environment variable.
    /// </summary>
    public IList<string> KnownNetworks { get; } = [];

    /// <summary>
    /// How many trusted proxies in a row may add themselves to <c>X-Forwarded-For</c>: 1 for one proxy, 2 for
    /// Cloudflare in front of Traefik, and so on. Each one must be trusted for the next address to be believed.
    /// </summary>
    public int ForwardLimit { get; set; } = 1;

    /// <summary>Applies these options; an address or network that cannot be read stops the server at start.</summary>
    internal void ApplyTo(ForwardedHeadersOptions forwarded)
    {
        ArgumentNullException.ThrowIfNull(forwarded);
        forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        forwarded.ForwardLimit = ForwardLimit is >= 1 and <= 5
            ? ForwardLimit
            : throw new InvalidOperationException($"{Section}:ForwardLimit must be between 1 and 5.");
        forwarded.KnownProxies.Clear();
        forwarded.KnownIPNetworks.Clear();
        forwarded.KnownProxies.Add(IPAddress.Loopback);
        forwarded.KnownProxies.Add(IPAddress.IPv6Loopback);
        foreach (string address in KnownProxies)
        {
            forwarded.KnownProxies.Add(IPAddress.TryParse(address, out IPAddress? parsed)
                ? parsed
                : throw new InvalidOperationException($"{Section}:KnownProxies has '{address}', which is not an IP address."));
        }

        foreach (string network in KnownNetworks.SelectMany(entry => entry.Split([',', ' ', ';', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)))
        {
            forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.TryParse(network, out System.Net.IPNetwork parsed)
                ? parsed
                : throw new InvalidOperationException($"{Section}:KnownNetworks has '{network}', which is not a network such as 172.18.0.0/16."));
        }
    }
}
