using System.Net;

using ErgApp.Contracts.V1.Accounts;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Server.Tests.Api;

public sealed class TokenLifetimeTests
{
    [Fact]
    public async Task AnAccessToken_StopsWorkingAfterTenMinutes()
    {
        FakeTimeProvider clock = new(DateTimeOffset.UtcNow);
        using ServerFactory server = new(clock: clock);
        (_, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        using HttpClient client = server.CreateClient().WithToken(admin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/v1/me", UriKind.Relative))).StatusCode);

        clock.Advance(TimeSpan.FromMinutes(11));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(new Uri("/v1/me", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task RotatingTheSigningKey_KeepsTokensOfTheOldKeyUntilItIsRemoved()
    {
        using ServerFactory before = new();
        (_, TokensResponse admin) = await before.BoxWithAdminAsync("Box", "admin@box.com");
        string newKey = ServerFactory.NewKeyPem();

        using ServerFactory bothKeys = before.WithSettings(new()
        {
            ["Tokens:SigningKeys:0:KeyId"] = "new-key",
            ["Tokens:SigningKeys:0:PrivateKeyPem"] = newKey,
            ["Tokens:SigningKeys:1:KeyId"] = "test-key",
            ["Tokens:SigningKeys:1:PrivateKeyPem"] = ServerFactory.SigningKeyPem,
        });
        using HttpClient stillValid = bothKeys.CreateClient().WithToken(admin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await stillValid.GetAsync(new Uri("/v1/me", UriKind.Relative))).StatusCode);

        using ServerFactory onlyNewKey = before.WithSettings(new()
        {
            ["Tokens:SigningKeys:0:KeyId"] = "new-key",
            ["Tokens:SigningKeys:0:PrivateKeyPem"] = newKey,
        });
        using HttpClient nowInvalid = onlyNewKey.CreateClient().WithToken(admin.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await nowInvalid.GetAsync(new Uri("/v1/me", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public void Starting_InProductionWithoutASigningKey_Fails()
    {
        using ServerFactory server = new(new()
        {
            ["Tokens:SigningKeys:0:KeyId"] = null,
            ["Tokens:SigningKeys:0:PrivateKeyPem"] = null,
        });

        InvalidOperationException failure = Assert.ThrowsAny<InvalidOperationException>(() => server.CreateClient());

        Assert.Contains("SigningKeys", failure.Message, StringComparison.Ordinal);
    }
}
