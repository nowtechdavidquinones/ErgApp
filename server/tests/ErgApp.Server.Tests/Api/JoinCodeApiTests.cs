using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;

namespace ErgApp.Server.Tests.Api;

public sealed class JoinCodeApiTests
{
    [Fact]
    public async Task AnAthleteSignsUpWithTheBoxsCode_WaitsWithoutAccess_UntilAManagerAcceptsThem()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box Splitbox", "admin@box.com");
        HttpClient manager = server.CreateClient().WithToken(admin.AccessToken);
        string code = (await (await manager.PostAsync(new Uri($"/v1/boxes/{boxId}/join-code", UriKind.Relative), null)).Content.ReadFromJsonAsync(ContractsJsonContext.Default.JoinCodeResponse))!.Code!;

        HttpResponseMessage signedUp = await SignUpAsync(server, $" {code[..4].ToLowerInvariant()}-{code[4..]} ", "eva@box.com");
        TokensResponse eva = (await signedUp.Content.ReadFromJsonAsync(ContractsJsonContext.Default.TokensResponse))!;
        HttpClient evas = server.CreateClient().WithToken(eva.AccessToken);
        AccountResponse waiting = (await evas.GetFromJsonAsync("/v1/me", ContractsJsonContext.Default.AccountResponse))!;
        HttpResponseMessage boxWhileWaiting = await evas.GetAsync(new Uri($"/v1/boxes/{boxId}", UriKind.Relative));
        IReadOnlyList<MemberResponse> requests = (await manager.GetFromJsonAsync($"/v1/boxes/{boxId}/members", ContractsJsonContext.Default.IReadOnlyListMemberResponse))!;
        Guid evaId = requests.Single(member => member.IsPending).UserId;

        HttpResponseMessage accepted = await manager.PostAsync(new Uri($"/v1/boxes/{boxId}/members/{evaId}/accept", UriKind.Relative), null);
        HttpResponseMessage boxOnceIn = await evas.GetAsync(new Uri($"/v1/boxes/{boxId}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, signedUp.StatusCode);
        Assert.False(eva.MustChangePassword);
        Assert.True(Assert.Single(waiting.Boxes).IsPending);
        Assert.Equal(ErrorCodes.PendingInBox, await ApiClient.CodeOfAsync(boxWhileWaiting));
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.OK, boxOnceIn.StatusCode);
    }

    [Fact]
    public async Task AWrongOrClosedCode_IsNotFound_AndNobodyButAManagerSeesOrChangesTheCode()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box Splitbox", "admin@box.com");
        CreatedMemberResponse ana = await server.AddMemberAsync(boxId, admin.AccessToken, "ana@box.com");
        HttpClient athlete = server.CreateClient().WithToken((await server.FirstSignInAsync("ana@box.com", ana.TemporaryPassword!)).AccessToken);
        HttpClient manager = server.CreateClient().WithToken(admin.AccessToken);
        JoinCodeResponse before = (await manager.GetFromJsonAsync($"/v1/boxes/{boxId}/join-code", ContractsJsonContext.Default.JoinCodeResponse))!;
        string code = (await (await manager.PostAsync(new Uri($"/v1/boxes/{boxId}/join-code", UriKind.Relative), null)).Content.ReadFromJsonAsync(ContractsJsonContext.Default.JoinCodeResponse))!.Code!;

        HttpResponseMessage athleteReads = await athlete.GetAsync(new Uri($"/v1/boxes/{boxId}/join-code", UriKind.Relative));
        HttpResponseMessage athleteChanges = await athlete.PostAsync(new Uri($"/v1/boxes/{boxId}/join-code", UriKind.Relative), null);
        HttpResponseMessage wrong = await SignUpAsync(server, "ZZZZZZZZ", "luis@box.com");
        HttpResponseMessage closed = await manager.DeleteAsync(new Uri($"/v1/boxes/{boxId}/join-code", UriKind.Relative));
        HttpResponseMessage oldCode = await SignUpAsync(server, code, "luis@box.com");

        Assert.Null(before.Code);
        Assert.Equal(8, code.Length);
        Assert.Equal(HttpStatusCode.Forbidden, athleteReads.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, athleteChanges.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, oldCode.StatusCode);
    }

    [Fact]
    public async Task SomeoneWithAnAccount_JoinsAnotherBoxWithItsCode_AndATakenEmailCannotSignUpAgain()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box Splitbox", "admin@box.com");
        (Guid otherBox, TokensResponse otherAdmin) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");
        HttpClient otherManager = server.CreateClient().WithToken(otherAdmin.AccessToken);
        string code = (await (await otherManager.PostAsync(new Uri($"/v1/boxes/{otherBox}/join-code", UriKind.Relative), null)).Content.ReadFromJsonAsync(ContractsJsonContext.Default.JoinCodeResponse))!.Code!;
        HttpClient firstAdmin = server.CreateClient().WithToken(admin.AccessToken);

        HttpResponseMessage joined = await firstAdmin.PostAsJsonAsync("/v1/me/boxes/join", new JoinBoxRequest(code), ContractsJsonContext.Default.JoinBoxRequest);
        HttpResponseMessage again = await firstAdmin.PostAsJsonAsync("/v1/me/boxes/join", new JoinBoxRequest(code), ContractsJsonContext.Default.JoinBoxRequest);
        HttpResponseMessage taken = await SignUpAsync(server, code, "admin@box.com");
        IReadOnlyList<MemberResponse> seenByOthers = (await firstAdmin.GetFromJsonAsync($"/v1/boxes/{boxId}/members", ContractsJsonContext.Default.IReadOnlyListMemberResponse))!;

        JoinedBoxResponse answer = (await joined.Content.ReadFromJsonAsync(ContractsJsonContext.Default.JoinedBoxResponse))!;
        Assert.Equal((otherBox, "Otro box", true), (answer.BoxId, answer.Name, answer.IsPending));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(ErrorCodes.EmailTaken, await ApiClient.CodeOfAsync(taken));
        Assert.DoesNotContain(seenByOthers, member => member.IsPending);
    }

    private static Task<HttpResponseMessage> SignUpAsync(ServerFactory server, string code, string email)
        => server.CreateClient().PostAsJsonAsync("/v1/auth/join", new JoinSignUpRequest(code, email, "Eva", ApiClient.GoodPassword, "Pixel 8"), ContractsJsonContext.Default.JoinSignUpRequest);
}
