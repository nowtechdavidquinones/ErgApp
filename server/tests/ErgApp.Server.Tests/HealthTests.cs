using System.Net;

namespace ErgApp.Server.Tests;

public sealed class HealthTests
{
    [Fact]
    public async Task Live_WhenTheServerRuns_IsHealthy()
    {
        using ServerFactory server = new();
        using HttpClient client = server.CreateClient();

        HttpResponseMessage response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Ready_WithTheDatabaseReachable_IsHealthy()
    {
        using ServerFactory server = new();
        using HttpClient client = server.CreateClient();

        HttpResponseMessage response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_WithoutTheDatabase_IsUnavailable()
    {
        using ServerFactory server = new(new() { ["Database:ApplyMigrationsOnStartup"] = "false" });
        using HttpClient client = server.CreateClient();

        HttpResponseMessage response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
