using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Server.Tests.Api;
using ErgApp.Server.Tests.Notifications;

namespace ErgApp.Server.Tests.Push;

public sealed class PushTestApiTests
{
    private const string Token = "fcm-token-of-this-phone-0123456789-abcdefghij";

    [Fact]
    public async Task ATestPush_GoesToThisPhoneOnly_AndSaysWhyNotWhenItCannot()
    {
        using ServerFactory server = new();
        (_, TokensResponse athlete) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        using HttpClient client = server.CreateClient().WithToken(athlete.AccessToken);

        PushTestResponse before = (await (await client.PostAsync(new Uri("/v1/me/push/test", UriKind.Relative), null)).Content.ReadFromJsonAsync(ContractsJsonContext.Default.PushTestResponse))!;
        (await client.PutAsJsonAsync("/v1/me/push", new PushDeviceRequest(Token, PushPlatforms.Android, "es"), ContractsJsonContext.Default.PushDeviceRequest)).EnsureSuccessStatusCode();
        PushTestResponse after = (await (await client.PostAsync(new Uri("/v1/me/push/test", UriKind.Relative), null)).Content.ReadFromJsonAsync(ContractsJsonContext.Default.PushTestResponse))!;

        Assert.Equal((true, false, false), (before.ServerReady, before.PhoneRegistered, before.Sent));
        Assert.Equal((true, true, true), (after.ServerReady, after.PhoneRegistered, after.Sent));
        Pushed pushed = Assert.Single(server.Pushes.Pushed);
        Assert.Equal((Token, "test", "Aviso de prueba: los avisos llegan a este móvil."), (pushed.Token, pushed.Tag, pushed.Body));
    }
}
