using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Platform;

namespace ErgApp.Server.Tests.Api;

public sealed class BoxAndPlatformApiTests
{
    [Fact]
    public async Task TheServerStarts_WithTheBoxAndPlatformAdminItsConfigurationNames()
    {
        string passwordFile = Path.GetTempFileName();
        await File.WriteAllTextAsync(passwordFile, "contraseña-de-arranque\n");
        try
        {
            using ServerFactory server = new(new()
            {
                ["Bootstrap:Box:Name"] = "Box de prueba",
                ["Bootstrap:Box:Admin:Email"] = "admin@box.com",
                ["Bootstrap:Box:Admin:Name"] = "Admin",
                ["Bootstrap:Box:Admin:PasswordFile"] = passwordFile,
                ["Bootstrap:PlatformAdmin:Email"] = "admin@box.com",
            });
            using HttpClient client = server.CreateClient();

            TokensResponse first = await client.SignInAsync("admin@box.com", "contraseña-de-arranque", server);
            AccountResponse? me = await client.WithToken(first.AccessToken).GetFromJsonAsync("/v1/me", ContractsJsonContext.Default.AccountResponse);

            Assert.True(first.MustChangePassword);
            Assert.True(me!.IsPlatformAdmin);
            Assert.Equal("Box de prueba", Assert.Single(me.Boxes).Name);
        }
        finally
        {
            File.Delete(passwordFile);
        }
    }

    [Fact]
    public async Task TheBoxEndpoints_DoNotExistForAnotherBoxsAdmin()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        (_, TokensResponse stranger) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");
        CreatedMemberResponse ana = await server.AddMemberAsync(boxId, admin.AccessToken, "ana@box.com", BoxRoles.Athlete);
        using HttpClient client = server.CreateClient().WithToken(stranger.AccessToken);

        HttpStatusCode[] statuses =
        [
            (await client.GetAsync(new Uri($"/v1/boxes/{boxId}", UriKind.Relative))).StatusCode,
            (await client.GetAsync(new Uri($"/v1/boxes/{boxId}/members", UriKind.Relative))).StatusCode,
            (await client.PutAsJsonAsync($"/v1/boxes/{boxId}", new RenameBoxRequest("Mío"), ContractsJsonContext.Default.RenameBoxRequest)).StatusCode,
            (await client.PutAsJsonAsync($"/v1/boxes/{boxId}/members/{ana.UserId}/role", new ChangeRoleRequest(BoxRoles.Admin), ContractsJsonContext.Default.ChangeRoleRequest)).StatusCode,
            (await client.DeleteAsync(new Uri($"/v1/boxes/{boxId}/members/{ana.UserId}", UriKind.Relative))).StatusCode,
        ];

        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.NotFound, status));
    }

    [Fact]
    public async Task TheBoxAdmin_SeesMembersWithEmails_AndTheLastAdminIsProtected()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        await server.AddMemberAsync(boxId, admin.AccessToken, "ana@box.com", BoxRoles.Coach);
        using HttpClient client = server.CreateClient().WithToken(admin.AccessToken);

        IReadOnlyList<MemberResponse>? members = await client.GetFromJsonAsync($"/v1/boxes/{boxId}/members", ContractsJsonContext.Default.IReadOnlyListMemberResponse);
        HttpResponseMessage stepDown = await client.PutAsJsonAsync($"/v1/boxes/{boxId}/members/{members![0].UserId}/role", new ChangeRoleRequest(BoxRoles.Athlete), ContractsJsonContext.Default.ChangeRoleRequest);

        Assert.Equal([("admin@box.com", BoxRoles.Admin), ("ana@box.com", BoxRoles.Coach)], members.Select(member => (member.Email, member.Role)));
        Assert.Equal(HttpStatusCode.Conflict, stepDown.StatusCode);
        Assert.Equal(ErrorCodes.LastAdmin, await ApiClient.CodeOfAsync(stepDown));
    }

    [Fact]
    public async Task ThePlatformEndpoints_DoNotExistForABoxAdmin()
    {
        using ServerFactory server = new();
        (_, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        using HttpClient client = server.CreateClient().WithToken(admin.AccessToken);

        HttpResponseMessage find = await client.GetAsync(new Uri("/v1/platform/accounts?email=admin@box.com", UriKind.Relative));
        HttpResponseMessage block = await client.PostAsJsonAsync($"/v1/platform/accounts/{Guid.NewGuid()}/block", new PlatformActionRequest("Prueba"), ContractsJsonContext.Default.PlatformActionRequest);

        Assert.Equal(HttpStatusCode.NotFound, find.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, block.StatusCode);
    }
}
