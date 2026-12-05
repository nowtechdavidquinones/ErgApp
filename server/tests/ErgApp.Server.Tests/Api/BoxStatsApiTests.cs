using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Stats;

namespace ErgApp.Server.Tests.Api;

public sealed class BoxStatsApiTests
{
    [Fact]
    public async Task ACoach_SeesOneAthletesHistoryInTheBox_AndNothingTheyKeptForThemselves()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        await Upload(server, box.Athlete, Free(box.Id, now.AddHours(-3), 2000));
        await Upload(server, box.Athlete, Free(null, now.AddHours(-2), 5000));
        await Upload(server, box.Coach, Free(box.Id, now.AddHours(-1), 1000));
        Guid ana = await IdOfAsync(server, box.Athlete);

        ResultsPageResponse anas = (await Client(server, box.Coach).GetFromJsonAsync($"/v1/boxes/{box.Id}/results?athlete={ana}", ContractsJsonContext.Default.ResultsPageResponse))!;
        HttpResponseMessage byAthlete = await Client(server, box.Athlete).GetAsync(new Uri($"/v1/boxes/{box.Id}/results?athlete={ana}", UriKind.Relative));

        ResultSummaryResponse only = Assert.Single(anas.Items);
        Assert.Equal((ana, 2000), (only.UserId, only.TotalMeters));
        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
    }

    [Fact]
    public async Task TheBoxNumbers_CountWhatWasSharedThisWeek_PerAthleteAndWeek()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        await Upload(server, box.Athlete, Free(box.Id, now.AddMinutes(-90), 2000));
        await Upload(server, box.Athlete, Free(box.Id, now.AddMinutes(-60), 3000));
        await Upload(server, box.Coach, Free(box.Id, now.AddMinutes(-30), 1000));
        await Upload(server, box.Coach, Free(null, now.AddMinutes(-200), 9000));

        BoxStatsResponse stats = (await Client(server, box.Coach).GetFromJsonAsync($"/v1/boxes/{box.Id}/stats", ContractsJsonContext.Default.BoxStatsResponse))!;
        HttpResponseMessage byAthlete = await Client(server, box.Athlete).GetAsync(new Uri($"/v1/boxes/{box.Id}/stats", UriKind.Relative));

        Assert.Equal(12, stats.Weeks.Count);
        BoxWeekResponse thisWeek = stats.Weeks[^1];
        Assert.Equal((3, 2, 6000L), (thisWeek.Workouts, thisWeek.Athletes, thisWeek.Meters));
        Assert.Equal((3, 2), (stats.Members, stats.ActiveLast30Days));
        Assert.Equal([5000L, 1000L], stats.TopThisMonth.Select(athlete => athlete.Meters));
        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
    }

    private static UploadResultRequest Free(Guid? boxId, DateTimeOffset at, int meters)
        => new(Guid.NewGuid(), boxId, "Entreno libre", ResultOrigins.Monitor, ResultScorings.Free, false, 0, false, at,
            [new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.None, 0, at, meters * 250, meters, meters / 20, 25, 180)]);

    private static async Task Upload(ServerFactory server, string token, UploadResultRequest result)
        => (await Client(server, token).PostAsJsonAsync("/v1/results", result, ContractsJsonContext.Default.UploadResultRequest)).EnsureSuccessStatusCode();

    private static async Task<Guid> IdOfAsync(ServerFactory server, string token)
        => (await Client(server, token).GetFromJsonAsync("/v1/me", ContractsJsonContext.Default.AccountResponse))!.Id;

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);

    private sealed record Box(Guid Id, string Manager, string Coach, string Athlete)
    {
        public static async Task<Box> CreateAsync(ServerFactory server)
        {
            (Guid boxId, TokensResponse manager) = await server.BoxWithAdminAsync("Box Splitbox", "admin@box.com");
            (await server.CreateClient().WithToken(manager.AccessToken).PutAsJsonAsync($"/v1/boxes/{boxId}/time-zone", new ChangeTimeZoneRequest(DaytimeZone.Id), ContractsJsonContext.Default.ChangeTimeZoneRequest)).EnsureSuccessStatusCode();
            CreatedMemberResponse coach = await server.AddMemberAsync(boxId, manager.AccessToken, "coach@box.com", isCoach: true);
            CreatedMemberResponse athlete = await server.AddMemberAsync(boxId, manager.AccessToken, "ana@box.com");
            return new Box(
                boxId,
                manager.AccessToken,
                (await server.FirstSignInAsync("coach@box.com", coach.TemporaryPassword!)).AccessToken,
                (await server.FirstSignInAsync("ana@box.com", athlete.TemporaryPassword!)).AccessToken);
        }
    }
}
