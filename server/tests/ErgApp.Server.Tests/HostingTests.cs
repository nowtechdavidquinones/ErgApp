using System.Net;

using ErgApp.Server.Api.Hosting;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Tests;

public sealed class HostingTests
{
    [Fact]
    public async Task EveryAnswer_CarriesTheSecurityHeadersAndNotTheServerName()
    {
        using ServerFactory server = new();
        using HttpClient client = server.CreateClient();

        HttpResponseMessage response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.False(response.Headers.Contains("Server"));
        Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Single(response, "X-Frame-Options"));
        Assert.Equal("no-referrer", Single(response, "Referrer-Policy"));
        Assert.Contains("default-src 'none'", Single(response, "Content-Security-Policy"), StringComparison.Ordinal);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData("1.0.0+15d2606f7f695b574065bcdd3a925e3048171d46", "1.0.0 (15d2606)")]
    [InlineData("1.0.0", "1.0.0")]
    [InlineData("1.0.0+", "1.0.0")]
    [InlineData(null, "?")]
    public void TheServerSaysWhichBuildItIs_WithTheShortCommitItCameFrom(string? informational, string described)
        => Assert.Equal(described, ServerVersion.Describe(informational));

    [Fact]
    public async Task AnUnknownAddressWithoutAToken_SaysNothingAboutWhatExists()
    {
        using ServerFactory server = new();
        using HttpClient client = server.CreateClient();

        HttpResponseMessage response = await client.GetAsync(new Uri("/nothing-here", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task TooManyRequestsFromOneClient_AreToldToWait()
    {
        using ServerFactory server = new(new() { ["RequestLimits:PermitsPerMinute"] = "2" });
        using HttpClient client = server.CreateClient();

        HttpStatusCode[] statuses = new HttpStatusCode[3];
        for (int request = 0; request < statuses.Length; request++)
        {
            statuses[request] = (await client.GetAsync(new Uri("/nothing-here", UriKind.Relative))).StatusCode;
        }

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public void Starting_WithoutAConnectionString_Fails()
    {
        using ServerFactory server = new(new() { ["Database:ConnectionString"] = string.Empty });

        OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => server.CreateClient());

        Assert.Contains("ConnectionString", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Starting_WithAnUnknownDatabase_Fails()
    {
        using ServerFactory server = new(new() { ["Database:Provider"] = "Oracle" });

        Assert.ThrowsAny<Exception>(() => server.CreateClient());
    }

    private static string Single(HttpResponseMessage response, string header) => Assert.Single(response.Headers.GetValues(header));
}
