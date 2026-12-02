using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Athletes;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Challenges;
using ErgApp.Contracts.V1.Results;

namespace ErgApp.Server.Tests.Api;

public sealed class ChallengeApiTests
{
    private static readonly DateOnly s_today = DaytimeZone.Today;

    private static ChallengeRequest ThisWeek(params string[] machines)
        => new("100 km", "Todo suma", s_today.AddDays(-3), s_today.AddDays(3), ChallengeMetrics.Meters, machines, 100_000);

    [Fact]
    public async Task EverythingSharedWithTheBox_OnTheChallengesMachinesAndDays_AddsUp()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        ChallengeResponse challenge = await CreateAsync(server, box, ThisWeek(ResultMachines.Row, ResultMachines.Ski));
        await Profile(server, box.Athlete, new AthleteProfileDto(Sexes.Female, 1990, null));
        DateTimeOffset now = DateTimeOffset.UtcNow;
        await Upload(server, box.Athlete, Free(box.Id, now.AddHours(-30), (ResultMachines.Row, 5000), (ResultMachines.Bike, 9000)));
        await Upload(server, box.Athlete, Free(box.Id, now.AddHours(-3), (ResultMachines.Ski, 2000)));
        await Upload(server, box.Athlete, Free(null, now.AddHours(-2), (ResultMachines.Row, 9000)));
        await Upload(server, box.Athlete, Free(box.Id, now.AddDays(-6), (ResultMachines.Row, 9000)));
        await Upload(server, box.Coach, Free(box.Id, now.AddHours(-1), (ResultMachines.Row, 4000)));
        await Upload(server, box.Manager, Free(box.Id, now.AddHours(-1), (ResultMachines.Row, 9999)) with { Origin = ResultOrigins.Manual });

        ChallengeRankingResponse standing = await RankingAsync(server, box, challenge.Id, box.Athlete, "");
        ChallengeRankingResponse women = await RankingAsync(server, box, challenge.Id, box.Coach, "?sex=female");

        Assert.Equal([(1, 7000L, 2), (2, 4000L, 1)], standing.Rows.Select(row => (row.Position, row.Total, row.Workouts)));
        Assert.Equal((1, 7000L), (standing.Mine.Position!.Value, standing.Mine.Total));
        Assert.Equal([(ResultMachines.Row, 5000L), (ResultMachines.Ski, 2000L)], standing.Mine.ByMachine.Select(machine => (machine.Machine, machine.Total)));
        Assert.Equal(4, standing.DaysLeft);
        Assert.Equal(7000, Assert.Single(women.Rows).Total);
        Assert.Null(women.Mine.Position);
        Assert.Equal(4000, women.Mine.Total);
    }

    [Fact]
    public async Task OnlyACoach_SetsUpAChallenge_ItCanChangeUntilItStarts_ThenOnlyItsTextAndALaterEnd()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        HttpClient coach = Client(server, box.Coach);
        ChallengeRequest nextMonth = ThisWeek(ResultMachines.Row) with { FirstDay = s_today.AddDays(1), LastDay = s_today.AddDays(30) };

        HttpResponseMessage byAthlete = await Client(server, box.Athlete).PostAsJsonAsync($"/v1/boxes/{box.Id}/challenges", ThisWeek(ResultMachines.Row), ContractsJsonContext.Default.ChallengeRequest);
        HttpResponseMessage noMachine = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/challenges", ThisWeek(), ContractsJsonContext.Default.ChallengeRequest);
        ChallengeResponse future = await CreateAsync(server, box, nextMonth);
        HttpResponseMessage beforeStart = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/challenges/{future.Id}", nextMonth with { Metric = ChallengeMetrics.Calories, Goal = null, Machines = [ResultMachines.Row, ResultMachines.Bike] }, ContractsJsonContext.Default.ChallengeRequest);
        ChallengeResponse started = await CreateAsync(server, box, ThisWeek(ResultMachines.Row));
        HttpResponseMessage otherMetric = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/challenges/{started.Id}", ThisWeek(ResultMachines.Row) with { Metric = ChallengeMetrics.Calories }, ContractsJsonContext.Default.ChallengeRequest);
        HttpResponseMessage endsSooner = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/challenges/{started.Id}", ThisWeek(ResultMachines.Row) with { LastDay = s_today }, ContractsJsonContext.Default.ChallengeRequest);
        HttpResponseMessage renamedAndLonger = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/challenges/{started.Id}", ThisWeek(ResultMachines.Row) with { Name = "100 km de diciembre", LastDay = s_today.AddDays(10) }, ContractsJsonContext.Default.ChallengeRequest);
        IReadOnlyList<ChallengeResponse>? list = await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/challenges", ContractsJsonContext.Default.IReadOnlyListChallengeResponse);
        HttpResponseMessage removed = await coach.DeleteAsync(new Uri($"/v1/boxes/{box.Id}/challenges/{future.Id}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
        Assert.Equal(ErrorCodes.InvalidChallenge, await ApiClient.CodeOfAsync(noMachine));
        Assert.Equal(HttpStatusCode.OK, beforeStart.StatusCode);
        Assert.Equal(ErrorCodes.ChallengeStarted, await ApiClient.CodeOfAsync(otherMetric));
        Assert.Equal(ErrorCodes.ChallengeStarted, await ApiClient.CodeOfAsync(endsSooner));
        Assert.Equal(HttpStatusCode.OK, renamedAndLonger.StatusCode);
        ChallengeResponse seenFuture = list!.Single(challenge => challenge.Id == future.Id);
        Assert.Equal((ChallengeMetrics.Calories, (long?)null), (seenFuture.Metric, seenFuture.Goal));
        Assert.Equal("100 km de diciembre", list!.Single(challenge => challenge.Id == started.Id).Name);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    [Fact]
    public async Task AHiddenChallengeRanking_ShowsAnAthleteOnlyTheirProgress_AndHiddenResultsDoNotAddUp()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        ChallengeResponse challenge = await CreateAsync(server, box, ThisWeek(ResultMachines.Row) with { HideRanking = true });
        DateTimeOffset now = DateTimeOffset.UtcNow;
        UploadResultRequest hidden = Free(box.Id, now.AddHours(-3), (ResultMachines.Row, 9000));
        await Upload(server, box.Athlete, Free(box.Id, now.AddHours(-4), (ResultMachines.Row, 5000)));
        await Upload(server, box.Athlete, hidden);
        await Upload(server, box.Manager, Free(box.Id, now.AddHours(-2), (ResultMachines.Row, 8000)));
        (await Client(server, box.Athlete).PutAsJsonAsync($"/v1/results/{hidden.Id}/hidden", new HideResultRequest(true), ContractsJsonContext.Default.HideResultRequest)).EnsureSuccessStatusCode();

        ChallengeRankingResponse seenByAna = await RankingAsync(server, box, challenge.Id, box.Athlete, "");
        ChallengeRankingResponse seenByCoach = await RankingAsync(server, box, challenge.Id, box.Coach, "");

        Assert.True(challenge.HideRanking);
        Assert.True(seenByAna.Hidden);
        Assert.Equal((0, 5000L), (Assert.Single(seenByAna.Rows).Position, seenByAna.Rows[0].Total));
        Assert.Equal(((int?)null, 5000L), (seenByAna.Mine.Position, seenByAna.Mine.Total));
        Assert.False(seenByCoach.Hidden);
        Assert.Equal([(1, 8000L), (2, 5000L)], seenByCoach.Rows.Select(row => (row.Position, row.Total)));
    }

    private static UploadResultRequest Free(Guid? boxId, DateTimeOffset at, params (string Machine, int Meters)[] pieces)
    {
        List<ResultSegmentDto> segments = [];
        DateTimeOffset start = at;
        foreach ((string machine, int meters) in pieces)
        {
            int ms = meters * 250;
            segments.Add(new ResultSegmentDto(machine, null, ResultTargets.None, 0, start, ms, meters, meters / 20, 25, 180));
            start = start.AddMilliseconds(ms + 30_000);
        }

        return new UploadResultRequest(Guid.NewGuid(), boxId, "Entreno libre", ResultOrigins.Monitor, ResultScorings.Free, false, 0, false, at, segments);
    }

    private static async Task<ChallengeResponse> CreateAsync(ServerFactory server, Box box, ChallengeRequest request)
    {
        HttpResponseMessage created = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/challenges", request, ContractsJsonContext.Default.ChallengeRequest);
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ChallengeResponse))!;
    }

    private static async Task<ChallengeRankingResponse> RankingAsync(ServerFactory server, Box box, Guid challengeId, string token, string query)
        => (await Client(server, token).GetFromJsonAsync($"/v1/boxes/{box.Id}/challenges/{challengeId}/ranking{query}", ContractsJsonContext.Default.ChallengeRankingResponse))!;

    private static async Task Profile(ServerFactory server, string token, AthleteProfileDto profile)
        => (await Client(server, token).PutAsJsonAsync("/v1/me/profile", profile, ContractsJsonContext.Default.AthleteProfileDto)).EnsureSuccessStatusCode();

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);

    private static async Task Upload(ServerFactory server, string token, UploadResultRequest result)
        => (await Client(server, token).PostAsJsonAsync("/v1/results", result, ContractsJsonContext.Default.UploadResultRequest)).EnsureSuccessStatusCode();

    private sealed record Box(Guid Id, string Manager, string Coach, string Athlete)
    {
        public static async Task<Box> CreateAsync(ServerFactory server)
        {
            (Guid boxId, TokensResponse manager) = await server.BoxWithAdminAsync("Box Thre3ways", "admin@box.com");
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
