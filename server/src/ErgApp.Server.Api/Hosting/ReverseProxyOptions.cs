namespace ErgApp.Server.Api.Hosting;

/// <summary>
/// The proxy in front of the server (nginx, IIS or Caddy on the VPS) that ends HTTPS. Only its addresses are trusted to
/// say who the real client is; anybody else claiming it is ignored.
/// </summary>
public sealed class ReverseProxyOptions
{
    public const string Section = "ReverseProxy";

    public IList<string> KnownProxies { get; } = [];
}
