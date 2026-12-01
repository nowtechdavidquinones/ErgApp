using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Contests;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;

namespace ErgApp.Server.Tests.Api;

public sealed class MyDataApiTests
{
    [Fact]
    public async Task TheExport_HoldsTheAccountItsBoxesAndItsResults()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        UploadResultRequest result = Result(DateTimeOffset.UtcNow.AddHours(-1), boxId, null);
        await Client(server, admin.AccessToken).PostAsJsonAsync("/v1/results", result, ContractsJsonContext.Default.UploadResultRequest);

        DataExportResponse? export = await Client(server, admin.AccessToken).GetFromJsonAsync("/v1/me/export", ContractsJsonContext.Default.DataExportResponse);

        Assert.Equal("admin@box.com", export!.Account.Email);
        Assert.Equal(boxId, Assert.Single(export.Boxes).BoxId);
        Assert.Equal(result.Id, Assert.Single(export.Results).Summary.Id);
        Assert.Single(export.Results[0].Segments);
        Assert.Contains(export.Sessions, session => session.IsCurrent);
    }

    [Fact]
    public async Task ForgettingTheAccount_NeedsItsPassword_AndNeverLeavesABoxWithoutAManager()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");

        HttpResponseMessage wrong = await Client(server, admin.AccessToken).PostAsJsonAsync("/v1/me/delete", new DeleteAccountRequest("no-es-esta"), ContractsJsonContext.Default.DeleteAccountRequest);
        HttpResponseMessage lastManager = await Client(server, admin.AccessToken).PostAsJsonAsync("/v1/me/delete", new DeleteAccountRequest(ApiClient.GoodPassword), ContractsJsonContext.Default.DeleteAccountRequest);

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(ErrorCodes.LastManager, await ApiClient.CodeOfAsync(lastManager));
        _ = boxId;
    }

    [Fact]
    public async Task AForgottenAthlete_IsGone_AndOthersKeepTheirResults_WithoutTheirContest()
    {
        using ServerFactory server = new();
        (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        CreatedMemberResponse member = await server.AddMemberAsync(boxId, admin.AccessToken, "ana@box.com");
        string ana = (await server.FirstSignInAsync("ana@box.com", member.TemporaryPassword!)).AccessToken;
        DateTimeOffset opens = DateTimeOffset.UtcNow.AddHours(-2);
        HttpResponseMessage created = await Client(server, ana).PostAsJsonAsync("/v1/contests", new ContestRequest("Duelo", null, ResultScorings.ForTime, false, null,
            [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500)], opens, opens.AddDays(1)), ContractsJsonContext.Default.ContestRequest);
        ContestResponse duel = (await created.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ContestResponse))!;
        await Client(server, admin.AccessToken).PostAsJsonAsync("/v1/contests/join", new JoinContestRequest(duel.Code), ContractsJsonContext.Default.JoinContestRequest);
        UploadResultRequest adminsResult = Result(opens.AddMinutes(10), boxId, duel.Id);
        await Client(server, admin.AccessToken).PostAsJsonAsync("/v1/results", adminsResult, ContractsJsonContext.Default.UploadResultRequest);
        UploadResultRequest anasResult = Result(opens.AddMinutes(20), boxId, duel.Id);
        await Client(server, ana).PostAsJsonAsync("/v1/results", anasResult, ContractsJsonContext.Default.UploadResultRequest);
        await Client(server, ana).PutAsync(new Uri($"/v1/results/{adminsResult.Id}/like", UriKind.Relative), null);

        HttpResponseMessage forgotten = await Client(server, ana).PostAsJsonAsync("/v1/me/delete", new DeleteAccountRequest(ApiClient.GoodPassword), ContractsJsonContext.Default.DeleteAccountRequest);
        HttpResponseMessage afterwards = await Client(server, ana).GetAsync(new Uri("/v1/me", UriKind.Relative));
        ResultResponse? kept = await Client(server, admin.AccessToken).GetFromJsonAsync($"/v1/results/{adminsResult.Id}", ContractsJsonContext.Default.ResultResponse);
        HttpResponseMessage anasGone = await Client(server, admin.AccessToken).GetAsync(new Uri($"/v1/results/{anasResult.Id}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NoContent, forgotten.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterwards.StatusCode);
        Assert.Equal(adminsResult.Id, kept!.Summary.Id);
        Assert.Equal(HttpStatusCode.NotFound, anasGone.StatusCode);
    }

    [Fact]
    public async Task MyResultsWithTheirSegments_ComeInPages_ForANewPhone()
    {
        using ServerFactory server = new();
        (_, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        HttpClient client = Client(server, admin.AccessToken);
        await client.PostAsJsonAsync("/v1/results", Result(DateTimeOffset.UtcNow.AddHours(-2), null, null), ContractsJsonContext.Default.UploadResultRequest);
        await client.PostAsJsonAsync("/v1/results", Result(DateTimeOffset.UtcNow.AddHours(-1), null, null), ContractsJsonContext.Default.UploadResultRequest);

        ResultsDetailPageResponse? first = await client.GetFromJsonAsync("/v1/me/results/full?take=1", ContractsJsonContext.Default.ResultsDetailPageResponse);
        ResultsDetailPageResponse? second = await client.GetFromJsonAsync($"/v1/me/results/full?take=1&before={Uri.EscapeDataString(first!.Next!.Value.ToString("O"))}", ContractsJsonContext.Default.ResultsDetailPageResponse);

        Assert.Single(Assert.Single(first.Items).Segments);
        Assert.NotEqual(first.Items[0].Summary.Id, Assert.Single(second!.Items).Summary.Id);
    }

    private static UploadResultRequest Result(DateTimeOffset at, Guid? boxId, Guid? contestId)
        => new(Guid.NewGuid(), boxId, "500 remo", ResultOrigins.Monitor, ResultScorings.ForTime, false, 1, false, at,
            [new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, at, 100_000, 500, 50, 28, 250)], ContestId: contestId);

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);
}
