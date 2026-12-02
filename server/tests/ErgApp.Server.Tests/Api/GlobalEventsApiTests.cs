using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Challenges;
using ErgApp.Contracts.V1.Contests;
using ErgApp.Contracts.V1.GlobalEvents;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Rescue;

using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Server.Tests.Api;

public sealed class GlobalEventsApiTests
{
    [Fact]
    public async Task APlatformAdmin_SetsUpAGlobalWod_AthletesOfAnyBoxSignUp_AndOnlySignedMonitorResultsRank()
    {
        using ServerFactory server = new();
        string admin = await PlatformAdminAsync(server);
        (Guid boxA, TokensResponse managerA) = await server.BoxWithAdminAsync("Box A", "a@box.com");
        (_, TokensResponse managerB) = await server.BoxWithAdminAsync("Box B", "b@box.com");
        DateTimeOffset now = DateTimeOffset.UtcNow;
        ContestRequest plan = new("Remo 2k global", "Para todos", ResultScorings.ForTime, true, null,
            [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 2000)], now.AddHours(-2), now.AddDays(3));

        HttpResponseMessage byManager = await Client(server, managerA.AccessToken).PostAsJsonAsync("/v1/platform/global/wods", new GlobalWodRequest(plan, "Evento"), ContractsJsonContext.Default.GlobalWodRequest);
        HttpResponseMessage noReason = await Client(server, admin).PostAsJsonAsync("/v1/platform/global/wods", new GlobalWodRequest(plan, ""), ContractsJsonContext.Default.GlobalWodRequest);
        HttpResponseMessage created = await Client(server, admin).PostAsJsonAsync("/v1/platform/global/wods", new GlobalWodRequest(plan, "Evento de diciembre"), ContractsJsonContext.Default.GlobalWodRequest);
        ContestResponse wod = (await created.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ContestResponse))!;

        GlobalEventsResponse seenBefore = (await Client(server, managerB.AccessToken).GetFromJsonAsync("/v1/global", ContractsJsonContext.Default.GlobalEventsResponse))!;
        HttpResponseMessage rankingBeforeJoining = await Client(server, managerB.AccessToken).GetAsync(new Uri($"/v1/contests/{wod.Id}/ranking", UriKind.Relative));
        HttpResponseMessage changedByAthlete = await Client(server, managerB.AccessToken).PutAsJsonAsync($"/v1/contests/{wod.Id}", plan, ContractsJsonContext.Default.ContestRequest);
        (await Client(server, managerA.AccessToken).PostAsync(new Uri($"/v1/global/wods/{wod.Id}/join", UriKind.Relative), null)).EnsureSuccessStatusCode();
        (await Client(server, managerB.AccessToken).PostAsync(new Uri($"/v1/global/wods/{wod.Id}/join", UriKind.Relative), null)).EnsureSuccessStatusCode();
        using ECDsa phone = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        (await Client(server, managerA.AccessToken).PutAsJsonAsync("/v1/me/device-key", new DeviceKeyRequest(Convert.ToBase64String(phone.ExportSubjectPublicKeyInfo())), ContractsJsonContext.Default.DeviceKeyRequest)).EnsureSuccessStatusCode();
        UploadResultRequest signed = TwoK(boxA, wod.Id, now.AddMinutes(-30), 420);
        signed = signed with { Signature = Convert.ToBase64String(phone.SignData(ResultSignatures.ContentOf(signed), HashAlgorithmName.SHA256)) };
        (await Client(server, managerA.AccessToken).PostAsJsonAsync("/v1/results", signed, ContractsJsonContext.Default.UploadResultRequest)).EnsureSuccessStatusCode();
        (await Client(server, managerB.AccessToken).PostAsJsonAsync("/v1/results", TwoK(null, wod.Id, now.AddMinutes(-20), 400), ContractsJsonContext.Default.UploadResultRequest)).EnsureSuccessStatusCode();
        ContestRankingResponse ranking = (await Client(server, managerB.AccessToken).GetFromJsonAsync($"/v1/contests/{wod.Id}/ranking", ContractsJsonContext.Default.ContestRankingResponse))!;
        GlobalEventsResponse seenAfter = (await Client(server, managerB.AccessToken).GetFromJsonAsync("/v1/global", ContractsJsonContext.Default.GlobalEventsResponse))!;

        Assert.Equal(HttpStatusCode.NotFound, byManager.StatusCode);
        Assert.Equal(ErrorCodes.ReasonRequired, await ApiClient.CodeOfAsync(noReason));
        Assert.Equal((true, false), (Assert.Single(seenBefore.Wods).IsGlobal, seenBefore.Wods[0].IsMember));
        Assert.Equal(HttpStatusCode.NotFound, rankingBeforeJoining.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, changedByAthlete.StatusCode);
        Assert.Equal(420_000, Assert.Single(ranking.Rows).TotalTimeMs);
        Assert.Equal((true, 2), (Assert.Single(seenAfter.Wods).IsMember, seenAfter.Wods[0].MemberCount));
    }

    [Fact]
    public async Task AGlobalChallenge_AddsUpWhatEachOneWhoSignedUpDid_InAnyBox_AndOnlyTheyCanSeeIt()
    {
        using ServerFactory server = new();
        string admin = await PlatformAdminAsync(server);
        (Guid boxA, TokensResponse managerA) = await server.BoxWithAdminAsync("Box A", "a@box.com");
        (_, TokensResponse managerB) = await server.BoxWithAdminAsync("Box B", "b@box.com");
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        ChallengeRequest challenge = new("Diciembre 100 km", null, today.AddDays(-2), today.AddDays(20), ChallengeMetrics.Meters, [ResultMachines.Row], 100_000);

        HttpResponseMessage created = await Client(server, admin).PostAsJsonAsync("/v1/platform/global/challenges", new GlobalChallengeRequest(challenge, "Reto solidario"), ContractsJsonContext.Default.GlobalChallengeRequest);
        ChallengeResponse saved = (await created.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ChallengeResponse))!;
        HttpResponseMessage beforeJoining = await Client(server, managerB.AccessToken).GetAsync(new Uri($"/v1/global/challenges/{saved.Id}/ranking", UriKind.Relative));
        (await Client(server, managerA.AccessToken).PostAsync(new Uri($"/v1/global/challenges/{saved.Id}/join", UriKind.Relative), null)).EnsureSuccessStatusCode();
        (await Client(server, managerB.AccessToken).PostAsync(new Uri($"/v1/global/challenges/{saved.Id}/join", UriKind.Relative), null)).EnsureSuccessStatusCode();
        using ECDsa phone = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        (await Client(server, managerA.AccessToken).PutAsJsonAsync("/v1/me/device-key", new DeviceKeyRequest(Convert.ToBase64String(phone.ExportSubjectPublicKeyInfo())), ContractsJsonContext.Default.DeviceKeyRequest)).EnsureSuccessStatusCode();
        UploadResultRequest signed = TwoK(boxA, null, DateTimeOffset.UtcNow.AddHours(-1), 420);
        signed = signed with { Signature = Convert.ToBase64String(phone.SignData(ResultSignatures.ContentOf(signed), HashAlgorithmName.SHA256)) };
        (await Client(server, managerA.AccessToken).PostAsJsonAsync("/v1/results", signed, ContractsJsonContext.Default.UploadResultRequest)).EnsureSuccessStatusCode();
        (await Client(server, managerB.AccessToken).PostAsJsonAsync("/v1/results", TwoK(null, null, DateTimeOffset.UtcNow.AddHours(-1), 400), ContractsJsonContext.Default.UploadResultRequest)).EnsureSuccessStatusCode();

        ChallengeRankingResponse ranking = (await Client(server, managerB.AccessToken).GetFromJsonAsync($"/v1/global/challenges/{saved.Id}/ranking", ContractsJsonContext.Default.ChallengeRankingResponse))!;
        HttpResponseMessage left = await Client(server, managerB.AccessToken).PostAsync(new Uri($"/v1/global/challenges/{saved.Id}/leave", UriKind.Relative), null);
        HttpResponseMessage afterLeaving = await Client(server, managerB.AccessToken).GetAsync(new Uri($"/v1/global/challenges/{saved.Id}/ranking", UriKind.Relative));

        Assert.Equal((true, Guid.Empty), (saved.IsGlobal, saved.BoxId));
        Assert.Equal(HttpStatusCode.NotFound, beforeJoining.StatusCode);
        ChallengeRankingRowResponse row = Assert.Single(ranking.Rows);
        Assert.Equal(2000, row.Total);
        Assert.Equal((0L, (int?)null), (ranking.Mine.Total, ranking.Mine.Position));
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, afterLeaving.StatusCode);
    }

    private static UploadResultRequest TwoK(Guid? boxId, Guid? contestId, DateTimeOffset at, int seconds) => new(
        Guid.NewGuid(), boxId, "Remo 2k global", ResultOrigins.Monitor, ResultScorings.ForTime, true, 1, false, at,
        [new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 2000, at, seconds * 1000, 2000, 120, 28, 230)],
        ContestId: contestId);

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);

    private static async Task<string> PlatformAdminAsync(ServerFactory server)
    {
        NewOrExisting platform = (await server.WithScopeAsync(services => services.GetRequiredService<ConsoleRescue>()
            .MakePlatformAdminAsync("plataforma@thre3ways.com", "Plataforma", CancellationToken.None))).Value!;
        return (await server.FirstSignInAsync("plataforma@thre3ways.com", platform.TemporaryPassword!)).AccessToken;
    }
}
