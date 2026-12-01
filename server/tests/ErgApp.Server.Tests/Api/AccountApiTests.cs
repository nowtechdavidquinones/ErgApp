using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;

namespace ErgApp.Server.Tests.Api;

public sealed class AccountApiTests
{
    [Fact]
    public async Task SignIn_WithAWrongPassword_IsUnauthorizedWithItsCode()
    {
        using ServerFactory server = new();
        using HttpClient client = server.CreateClient();
        await server.BoxWithAdminAsync("Box", "admin@box.com");

        HttpResponseMessage response = await client.PostAsJsonAsync("/v1/auth/sign-in", new SignInRequest("admin@box.com", "mal", null), ContractsJsonContext.Default.SignInRequest);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(ErrorCodes.InvalidCredentials, await ApiClient.CodeOfAsync(response));
    }

    [Fact]
    public async Task Me_ShowsTheAccountAndItsBoxesWithTheirRoles()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box Thre3ways", "admin@box.com");
        using HttpClient client = server.CreateClient().WithToken(admin.AccessToken);

        AccountResponse? me = await client.GetFromJsonAsync("/v1/me", ContractsJsonContext.Default.AccountResponse);

        Assert.Equal("admin@box.com", me!.Email);
        Assert.False(me.MustChangePassword);
        BoxMembershipResponse box = Assert.Single(me.Boxes);
        Assert.Equal((boxId, "Box Thre3ways", BoxRoles.Admin), (box.BoxId, box.Name, box.Role));
    }

    [Fact]
    public async Task AnAdminAddsAMember_AndOtherBoxesAdminsAndAthletesCannot()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        (_, TokensResponse otherAdmin) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");
        CreatedMemberResponse ana = await server.AddMemberAsync(boxId, admin.AccessToken, "ana@box.com", BoxRoles.Athlete);
        TokensResponse anaTokens = await server.FirstSignInAsync("ana@box.com", ana.TemporaryPassword!);

        HttpResponseMessage fromOtherBox = await Post(server, otherAdmin.AccessToken, boxId, "pau@box.com");
        HttpResponseMessage fromAthlete = await Post(server, anaTokens.AccessToken, boxId, "pau@box.com");
        HttpResponseMessage badRole = await Post(server, admin.AccessToken, boxId, "pau@box.com", "owner");

        Assert.Equal(HttpStatusCode.NotFound, fromOtherBox.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, fromAthlete.StatusCode);
        Assert.Equal(ErrorCodes.InvalidRole, await ApiClient.CodeOfAsync(badRole));
    }

    [Fact]
    public async Task AnotherUsersSession_CannotBeEnded()
    {
        using ServerFactory server = new();
        (_, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        (_, TokensResponse other) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");
        using HttpClient client = server.CreateClient().WithToken(admin.AccessToken);

        HttpResponseMessage response = await client.DeleteAsync(new Uri($"/v1/auth/sessions/{other.SessionId}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using HttpClient otherClient = server.CreateClient().WithToken(other.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await otherClient.GetAsync(new Uri("/v1/me", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task SignOutEverywhere_LeavesEveryDeviceOutAtOnce()
    {
        using ServerFactory server = new();
        (_, TokensResponse phone) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        using HttpClient anonymous = server.CreateClient();
        TokensResponse tablet = await anonymous.SignInAsync("admin@box.com");
        using HttpClient phoneClient = server.CreateClient().WithToken(phone.AccessToken);
        using HttpClient tabletClient = server.CreateClient().WithToken(tablet.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await tabletClient.GetAsync(new Uri("/v1/me", UriKind.Relative))).StatusCode);

        HttpResponseMessage revoked = await phoneClient.PostAsJsonAsync("/v1/auth/sessions/revoke-all", new RevokeAllSessionsRequest(ApiClient.GoodPassword), ContractsJsonContext.Default.RevokeAllSessionsRequest);

        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await phoneClient.GetAsync(new Uri("/v1/me", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await tabletClient.GetAsync(new Uri("/v1/me", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task Refresh_RotatesAndAReusedTokenEndsTheSession()
    {
        using ServerFactory server = new();
        (_, TokensResponse first) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        using HttpClient client = server.CreateClient();

        HttpResponseMessage renewed = await Refresh(client, first.RefreshToken);
        TokensResponse second = (await renewed.Content.ReadFromJsonAsync(ContractsJsonContext.Default.TokensResponse))!;
        HttpResponseMessage reused = await Refresh(client, first.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
        Assert.Equal(ErrorCodes.InvalidRefreshToken, await ApiClient.CodeOfAsync(reused));
        using HttpClient withSecond = server.CreateClient().WithToken(second.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await withSecond.GetAsync(new Uri("/v1/me", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task Register_IsClosedUnlessSwitchedOn()
    {
        using ServerFactory server = new();
        using HttpClient client = server.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/v1/auth/register", new RegisterRequest("ana@box.com", "Ana", ApiClient.GoodPassword, null), ContractsJsonContext.Default.RegisterRequest);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ErrorCodes.RegistrationClosed, await ApiClient.CodeOfAsync(response));
    }

    [Fact]
    public async Task SignInAttempts_AreLimitedPerAddress()
    {
        using ServerFactory server = new(new() { ["RequestLimits:CredentialAttemptsPerMinute"] = "3" });
        using HttpClient client = server.CreateClient();

        HttpStatusCode last = HttpStatusCode.OK;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            last = (await client.PostAsJsonAsync("/v1/auth/sign-in", new SignInRequest("a@b.com", "x", null), ContractsJsonContext.Default.SignInRequest)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    private static async Task<HttpResponseMessage> Post(ServerFactory server, string token, Guid boxId, string email, string role = BoxRoles.Athlete)
    {
        using HttpClient client = server.CreateClient().WithToken(token);
        return await client.PostAsJsonAsync($"/v1/boxes/{boxId}/members", new CreateMemberRequest(email, "Pau", role), ContractsJsonContext.Default.CreateMemberRequest);
    }

    private static Task<HttpResponseMessage> Refresh(HttpClient client, string refreshToken)
        => client.PostAsJsonAsync("/v1/auth/refresh", new RefreshRequest(refreshToken), ContractsJsonContext.Default.RefreshRequest);
}
