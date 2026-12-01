using System.Net;

using ErgApp.Server.Api.Hosting;

using Microsoft.AspNetCore.Builder;

namespace ErgApp.Server.Tests;

/// <summary>Only the proxies of this installation may say who the real client is (it counts for rate limits and audit).</summary>
public sealed class ReverseProxyTests
{
    [Fact]
    public void TraefiksDockerNetworkAndCloudflare_CanBeTrusted()
    {
        ReverseProxyOptions proxy = new() { ForwardLimit = 2 };
        proxy.KnownNetworks.Add("172.18.0.0/16");
        proxy.KnownProxies.Add("10.0.0.5");
        ForwardedHeadersOptions forwarded = new();

        proxy.ApplyTo(forwarded);

        Assert.Equal(2, forwarded.ForwardLimit);
        Assert.Contains(forwarded.KnownIPNetworks, network => network.Contains(IPAddress.Parse("172.18.3.7")));
        Assert.Contains(IPAddress.Parse("10.0.0.5"), forwarded.KnownProxies);
        Assert.Contains(IPAddress.Loopback, forwarded.KnownProxies);
    }

    [Fact]
    public void AWholeListOfNetworks_FitsInOneSetting()
    {
        ReverseProxyOptions proxy = new();
        proxy.KnownNetworks.Add("173.245.48.0/20, 103.21.244.0/22 2400:cb00::/32");
        ForwardedHeadersOptions forwarded = new();

        proxy.ApplyTo(forwarded);

        Assert.Equal(3, forwarded.KnownIPNetworks.Count);
        Assert.Contains(forwarded.KnownIPNetworks, network => network.Contains(IPAddress.Parse("2400:cb00::1")));
    }

    [Fact]
    public void ByDefault_OnlyTheMachineItselfIsTrusted()
    {
        ForwardedHeadersOptions forwarded = new();

        new ReverseProxyOptions().ApplyTo(forwarded);

        Assert.Equal(1, forwarded.ForwardLimit);
        Assert.Empty(forwarded.KnownIPNetworks);
        Assert.Equal([IPAddress.Loopback, IPAddress.IPv6Loopback], forwarded.KnownProxies);
    }

    [Theory]
    [InlineData("traefik", null, 1)]
    [InlineData(null, "172.18.0.0/99", 1)]
    [InlineData(null, null, 0)]
    public void AnAddressOrLimitItCannotRead_StopsTheServer(string? proxyAddress, string? network, int limit)
    {
        ReverseProxyOptions proxy = new() { ForwardLimit = limit };
        if (proxyAddress is not null)
        {
            proxy.KnownProxies.Add(proxyAddress);
        }

        if (network is not null)
        {
            proxy.KnownNetworks.Add(network);
        }

        Assert.Throws<InvalidOperationException>(() => proxy.ApplyTo(new ForwardedHeadersOptions()));
    }
}
