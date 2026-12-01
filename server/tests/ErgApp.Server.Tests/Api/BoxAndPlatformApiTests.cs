using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Rescue;

using Microsoft.Extensions.DependencyInjection;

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
    public async Task TheBoxEndpoints_DoNotExistForAnotherBoxsManager()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        (_, TokensResponse stranger) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");
        CreatedMemberResponse ana = await server.AddMemberAsync(boxId, admin.AccessToken, "ana@box.com");
        using HttpClient client = server.CreateClient().WithToken(stranger.AccessToken);

        HttpStatusCode[] statuses =
        [
            (await client.GetAsync(new Uri($"/v1/boxes/{boxId}", UriKind.Relative))).StatusCode,
            (await client.GetAsync(new Uri($"/v1/boxes/{boxId}/members", UriKind.Relative))).StatusCode,
            (await client.PutAsJsonAsync($"/v1/boxes/{boxId}", new RenameBoxRequest("Mío"), ContractsJsonContext.Default.RenameBoxRequest)).StatusCode,
            (await client.PutAsJsonAsync($"/v1/boxes/{boxId}/members/{ana.UserId}/permissions", new ChangePermissionsRequest(true, true), ContractsJsonContext.Default.ChangePermissionsRequest)).StatusCode,
            (await client.DeleteAsync(new Uri($"/v1/boxes/{boxId}/members/{ana.UserId}", UriKind.Relative))).StatusCode,
        ];

        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.NotFound, status));
    }

    [Fact]
    public async Task TheManager_SeesMembersWithEmails_AndTheLastManagerIsProtected()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        await server.AddMemberAsync(boxId, admin.AccessToken, "ana@box.com", isCoach: true);
        using HttpClient client = server.CreateClient().WithToken(admin.AccessToken);

        IReadOnlyList<MemberResponse>? members = await client.GetFromJsonAsync($"/v1/boxes/{boxId}/members", ContractsJsonContext.Default.IReadOnlyListMemberResponse);
        HttpResponseMessage stepDown = await client.PutAsJsonAsync($"/v1/boxes/{boxId}/members/{members![0].UserId}/permissions", new ChangePermissionsRequest(false, true), ContractsJsonContext.Default.ChangePermissionsRequest);

        Assert.Equal([("admin@box.com", true, true), ("ana@box.com", false, true)], members.Select(member => (member.Email, member.CanManage, member.IsCoach)));
        Assert.Equal(HttpStatusCode.Conflict, stepDown.StatusCode);
        Assert.Equal(ErrorCodes.LastManager, await ApiClient.CodeOfAsync(stepDown));
    }

    [Fact]
    public async Task TheManager_SetsTheBoxsClock_ToARealTimeZone()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        using HttpClient client = server.CreateClient().WithToken(admin.AccessToken);

        HttpResponseMessage unknown = await client.PutAsJsonAsync($"/v1/boxes/{boxId}/time-zone", new ChangeTimeZoneRequest("Mars/Olympus"), ContractsJsonContext.Default.ChangeTimeZoneRequest);
        HttpResponseMessage changed = await client.PutAsJsonAsync($"/v1/boxes/{boxId}/time-zone", new ChangeTimeZoneRequest("Atlantic/Canary"), ContractsJsonContext.Default.ChangeTimeZoneRequest);
        BoxResponse? box = await client.GetFromJsonAsync($"/v1/boxes/{boxId}", ContractsJsonContext.Default.BoxResponse);

        Assert.Equal(ErrorCodes.InvalidTimeZone, await ApiClient.CodeOfAsync(unknown));
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal("Atlantic/Canary", box!.TimeZone);
    }

    [Fact]
    public async Task TheManager_SuspendsAndReactivatesAMember_AndResetsTheirPassword()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        CreatedMemberResponse ana = await server.AddMemberAsync(boxId, admin.AccessToken, "ana@box.com");
        TokensResponse anaTokens = await server.FirstSignInAsync("ana@box.com", ana.TemporaryPassword!);
        using HttpClient client = server.CreateClient().WithToken(admin.AccessToken);
        using HttpClient anaClient = server.CreateClient().WithToken(anaTokens.AccessToken);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync(new Uri($"/v1/boxes/{boxId}/members/{ana.UserId}/suspend", UriKind.Relative), null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anaClient.GetAsync(new Uri($"/v1/boxes/{boxId}", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync(new Uri($"/v1/boxes/{boxId}/members/{ana.UserId}/reactivate", UriKind.Relative), null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anaClient.GetAsync(new Uri($"/v1/boxes/{boxId}", UriKind.Relative))).StatusCode);

        HttpResponseMessage reset = await client.PostAsync(new Uri($"/v1/boxes/{boxId}/members/{ana.UserId}/reset-password", UriKind.Relative), null);
        TemporaryPasswordResponse temporary = (await reset.Content.ReadFromJsonAsync(ContractsJsonContext.Default.TemporaryPasswordResponse))!;

        Assert.Equal(HttpStatusCode.Unauthorized, (await anaClient.GetAsync(new Uri($"/v1/boxes/{boxId}", UriKind.Relative))).StatusCode);
        Assert.True((await server.CreateClient().SignInAsync("ana@box.com", temporary.TemporaryPassword, server)).MustChangePassword);
    }

    [Fact]
    public async Task ThePlatformEndpoints_DoNotExistForABoxManager()
    {
        using ServerFactory server = new();
        (_, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        using HttpClient client = server.CreateClient().WithToken(admin.AccessToken);

        HttpResponseMessage find = await client.GetAsync(new Uri("/v1/platform/accounts?email=admin@box.com", UriKind.Relative));
        HttpResponseMessage block = await client.PostAsJsonAsync($"/v1/platform/accounts/{Guid.NewGuid()}/block", new PlatformActionRequest("Prueba"), ContractsJsonContext.Default.PlatformActionRequest);

        Assert.Equal(HttpStatusCode.NotFound, find.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, block.StatusCode);
    }

    [Fact]
    public async Task ThePlatformAdmin_CreatesBoxesAndSeesWhoManagesThem_ButNotTheirMembers()
    {
        using ServerFactory server = new();
        TokensResponse platform = await PlatformAdminAsync(server);
        using HttpClient client = server.CreateClient().WithToken(platform.AccessToken);

        HttpResponseMessage noReason = await client.PostAsJsonAsync("/v1/platform/boxes", new CreatePlatformBoxRequest("Box nuevo", "jefa@nuevo.com", "Jefa", " "), ContractsJsonContext.Default.CreatePlatformBoxRequest);
        HttpResponseMessage created = await client.PostAsJsonAsync("/v1/platform/boxes", new CreatePlatformBoxRequest("Box nuevo", "jefa@nuevo.com", "Jefa", "Alta del box"), ContractsJsonContext.Default.CreatePlatformBoxRequest);
        CreatedPlatformBoxResponse box = (await created.Content.ReadFromJsonAsync(ContractsJsonContext.Default.CreatedPlatformBoxResponse))!;
        TokensResponse manager = await server.FirstSignInAsync("jefa@nuevo.com", box.TemporaryPassword!);
        await server.AddMemberAsync(box.BoxId, manager.AccessToken, "ana@nuevo.com");
        IReadOnlyList<PlatformBoxResponse>? boxes = await client.GetFromJsonAsync("/v1/platform/boxes", ContractsJsonContext.Default.IReadOnlyListPlatformBoxResponse);

        Assert.Equal(ErrorCodes.ReasonRequired, await ApiClient.CodeOfAsync(noReason));
        PlatformBoxResponse seen = Assert.Single(boxes!);
        Assert.Equal(("Box nuevo", 2, false), (seen.Name, seen.MemberCount, seen.IsSuspended));
        Assert.Equal(["jefa@nuevo.com"], seen.ManagerEmails);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(new Uri($"/v1/boxes/{box.BoxId}/members", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task ThePlatformAdmin_GivesABoxANewManager_ButNeverThemselves()
    {
        using ServerFactory server = new();
        (Guid boxId, _) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        TokensResponse platform = await PlatformAdminAsync(server);
        using HttpClient client = server.CreateClient().WithToken(platform.AccessToken);

        HttpResponseMessage self = await client.PostAsJsonAsync($"/v1/platform/boxes/{boxId}/managers", new AssignManagerRequest("plataforma@thre3ways.com", null, "Entrar"), ContractsJsonContext.Default.AssignManagerRequest);
        HttpResponseMessage assigned = await client.PostAsJsonAsync($"/v1/platform/boxes/{boxId}/managers", new AssignManagerRequest("nueva@box.com", "Nueva", "El manager se fue"), ContractsJsonContext.Default.AssignManagerRequest);
        AssignedManagerResponse nueva = (await assigned.Content.ReadFromJsonAsync(ContractsJsonContext.Default.AssignedManagerResponse))!;
        TokensResponse tokens = await server.FirstSignInAsync("nueva@box.com", nueva.TemporaryPassword!);
        AccountResponse? me = await server.CreateClient().WithToken(tokens.AccessToken).GetFromJsonAsync("/v1/me", ContractsJsonContext.Default.AccountResponse);

        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.True(Assert.Single(me!.Boxes).CanManage);
    }

    [Fact]
    public async Task ThePlatformAdmin_ResetsPasswordsAndManagesPlatformAdmins_ButNotThemselves()
    {
        using ServerFactory server = new();
        (_, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        TokensResponse platform = await PlatformAdminAsync(server);
        using HttpClient client = server.CreateClient().WithToken(platform.AccessToken);
        PlatformAccountResponse account = (await client.GetFromJsonAsync("/v1/platform/accounts?email=admin@box.com", ContractsJsonContext.Default.PlatformAccountResponse))!;
        PlatformAccountResponse mine = (await client.GetFromJsonAsync("/v1/platform/accounts?email=plataforma@thre3ways.com", ContractsJsonContext.Default.PlatformAccountResponse))!;

        HttpResponseMessage reset = await client.PostAsJsonAsync($"/v1/platform/accounts/{account.Id}/reset-password", new PlatformActionRequest("Perdió la contraseña"), ContractsJsonContext.Default.PlatformActionRequest);
        TemporaryPasswordResponse temporary = (await reset.Content.ReadFromJsonAsync(ContractsJsonContext.Default.TemporaryPasswordResponse))!;
        HttpResponseMessage resetSelf = await client.PostAsJsonAsync($"/v1/platform/accounts/{mine.Id}/reset-password", new PlatformActionRequest("Probar"), ContractsJsonContext.Default.PlatformActionRequest);
        HttpResponseMessage revokeSelf = await client.PostAsJsonAsync($"/v1/platform/admins/{mine.Id}/revoke", new PlatformActionRequest("Probar"), ContractsJsonContext.Default.PlatformActionRequest);
        HttpResponseMessage grant = await client.PostAsJsonAsync("/v1/platform/admins", new GrantPlatformAdminRequest("admin@box.com", "Segundo admin"), ContractsJsonContext.Default.GrantPlatformAdminRequest);
        IReadOnlyList<PlatformAdminResponse>? admins = await client.GetFromJsonAsync("/v1/platform/admins", ContractsJsonContext.Default.IReadOnlyListPlatformAdminResponse);

        Assert.Equal(HttpStatusCode.Unauthorized, (await server.CreateClient().WithToken(admin.AccessToken).GetAsync(new Uri("/v1/me", UriKind.Relative))).StatusCode);
        Assert.True((await server.CreateClient().SignInAsync("admin@box.com", temporary.TemporaryPassword, server)).MustChangePassword);
        Assert.Equal(HttpStatusCode.Forbidden, resetSelf.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, revokeSelf.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, grant.StatusCode);
        Assert.Equal(["admin@box.com", "plataforma@thre3ways.com"], admins!.Select(user => user.Email));
    }

    private static async Task<TokensResponse> PlatformAdminAsync(ServerFactory server)
    {
        NewOrExisting platform = (await server.WithScopeAsync(services => services.GetRequiredService<ConsoleRescue>()
            .MakePlatformAdminAsync("plataforma@thre3ways.com", "Plataforma", CancellationToken.None))).Value!;
        return await server.FirstSignInAsync("plataforma@thre3ways.com", platform.TemporaryPassword!);
    }
}
