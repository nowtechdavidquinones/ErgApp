using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Athletes;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Live;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;

namespace ErgApp.Server.Tests.Api;

public sealed class LiveApiTests
{
    private static readonly DateOnly s_today = DaytimeZone.Today;

    private static WodRequest TwoK(DateOnly day) => new(day, "2000 m", null, ResultScorings.ForTime, true, null,
        [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 2000)]);

    [Fact]
    public async Task ACoachOpensTheDirecto_AnAthleteJoinsWithTheirNickname_AndThePairedScreenSeesNamesAndNumbersOnly()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        (await Client(server, box.Athlete).PutAsJsonAsync("/v1/me/profile", new AthleteProfileDto(Sexes.Female, 1990, null, "  La   Rayo "), ContractsJsonContext.Default.AthleteProfileDto)).EnsureSuccessStatusCode();
        WodResponse wod = await CreateWodAsync(server, box);

        LiveSnapshotResponse opened = await OpenAsync(server, box, wod.Id, LiveModes.Together);
        IReadOnlyList<LiveSummaryResponse> seen = (await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/live", ContractsJsonContext.Default.IReadOnlyListLiveSummaryResponse))!;
        LiveMeResponse joined = await ReadAsync(await Client(server, box.Athlete).PostAsync(new Uri($"/v1/live/{opened.Id}/join", UriKind.Relative), null), ContractsJsonContext.Default.LiveMeResponse);
        ScreenPairingResponse screen = await ReadAsync(await server.CreateClient().PostAsync(new Uri("/v1/tv", UriKind.Relative), null), ContractsJsonContext.Default.ScreenPairingResponse);
        ScreenStateResponse waiting = await ScreenAsync(server, screen.Token);
        HttpResponseMessage paired = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/live/{opened.Id}/screens", new PairScreenRequest(screen.Code.ToLowerInvariant()), ContractsJsonContext.Default.PairScreenRequest);
        await Client(server, box.Coach).PostAsync(new Uri($"/v1/boxes/{box.Id}/live/{opened.Id}/start", UriKind.Relative), null);
        ScreenStateResponse watching = await ScreenAsync(server, screen.Token);
        LiveSnapshotResponse coachView = (await Client(server, box.Coach).GetFromJsonAsync($"/v1/boxes/{box.Id}/live/{opened.Id}", ContractsJsonContext.Default.LiveSnapshotResponse))!;

        Assert.Equal((LiveModes.Together, LivePhases.Waiting, "2000 m"), (opened.Mode, opened.Phase, opened.Wod.Title));
        LiveSummaryResponse summary = Assert.Single(seen);
        Assert.Equal((opened.Id, false), (summary.Id, summary.Joined));
        Assert.Equal((LivePhases.Waiting, 1, false), (joined.Phase, joined.Heat, joined.MyTurn));
        Assert.Equal(8, screen.Code.Length);
        Assert.Equal((false, screen.Code), (waiting.Paired, waiting.Code));
        Assert.Equal(HttpStatusCode.OK, paired.StatusCode);
        Assert.True(watching.Paired);
        LiveAthleteResponse onScreen = Assert.Single(watching.Live!.Athletes);
        Assert.Equal(("La Rayo", (Guid?)null, Sexes.Female), (onScreen.Name, onScreen.UserId, onScreen.Sex));
        Assert.Equal((LivePhases.Countdown, LiveViews.Race), (watching.Live.Phase, watching.Live.View));
        Assert.Empty(watching.Live.Screens);
        Assert.NotNull(Assert.Single(coachView.Athletes).UserId);
        Assert.Single(coachView.Screens);
    }

    [Fact]
    public async Task TheAthletesPhone_SendsItsNumbers_SeesTheCountdownOnTheServersClock_AndIsToldOfAFalseStart()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateWodAsync(server, box);
        LiveSnapshotResponse opened = await OpenAsync(server, box, wod.Id, LiveModes.Together);
        HttpClient athlete = Client(server, box.Athlete);
        (await athlete.PostAsync(new Uri($"/v1/live/{opened.Id}/join", UriKind.Relative), null)).EnsureSuccessStatusCode();

        await Client(server, box.Coach).PostAsync(new Uri($"/v1/boxes/{box.Id}/live/{opened.Id}/prepare", UriKind.Relative), null);
        LiveMeResponse ready = await ReadAsync(await athlete.PostAsJsonAsync($"/v1/live/{opened.Id}/ready", new LiveReadyRequest(true), ContractsJsonContext.Default.LiveReadyRequest), ContractsJsonContext.Default.LiveMeResponse);
        await Client(server, box.Coach).PostAsync(new Uri($"/v1/boxes/{box.Id}/live/{opened.Id}/start", UriKind.Relative), null);
        LiveMeResponse tooSoon = await ReadAsync(await SampleAsync(athlete, opened.Id, Sample(meters: 12)), ContractsJsonContext.Default.LiveMeResponse);
        HttpResponseMessage impossible = await SampleAsync(athlete, opened.Id, Sample(meters: 12) with { Progress = 2 });
        HttpResponseMessage coachOnly = await athlete.PostAsync(new Uri($"/v1/boxes/{box.Id}/live/{opened.Id}/start", UriKind.Relative), null);

        Assert.Equal((LivePhases.Preparing, true, true), (ready.Phase, ready.Ready, ready.MyTurn));
        Assert.Equal(LivePhases.Countdown, tooSoon.Phase);
        Assert.True(tooSoon.FalseStart);
        Assert.InRange((tooSoon.StartsAt!.Value - tooSoon.ServerNow).TotalSeconds, 5, 10);
        Assert.Equal(ErrorCodes.InvalidLive, await ApiClient.CodeOfAsync(impossible));
        Assert.Equal(HttpStatusCode.Forbidden, coachOnly.StatusCode);
    }

    [Fact]
    public async Task ADirectoOfAnotherBox_DoesNotExist_ForSomeoneOutsideIt()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        (Guid otherBox, TokensResponse otherAdmin) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");
        WodResponse wod = await CreateWodAsync(server, box);
        LiveSnapshotResponse opened = await OpenAsync(server, box, wod.Id, LiveModes.Free);
        HttpClient outsider = Client(server, otherAdmin.AccessToken);

        HttpResponseMessage join = await outsider.PostAsync(new Uri($"/v1/live/{opened.Id}/join", UriKind.Relative), null);
        HttpResponseMessage sample = await SampleAsync(outsider, opened.Id, Sample(meters: 100));
        HttpResponseMessage read = await outsider.GetAsync(new Uri($"/v1/boxes/{otherBox}/live/{opened.Id}", UriKind.Relative));
        HttpResponseMessage pair = await outsider.PostAsJsonAsync($"/v1/boxes/{otherBox}/live/{opened.Id}/screens", new PairScreenRequest("ABCDEFGH"), ContractsJsonContext.Default.PairScreenRequest);

        Assert.Equal(HttpStatusCode.NotFound, join.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, sample.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, pair.StatusCode);
    }

    [Fact]
    public async Task AWrongScreenCode_IsRefused_AndADisconnectedScreen_GoesBackToAskingForACode()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateWodAsync(server, box);
        LiveSnapshotResponse opened = await OpenAsync(server, box, wod.Id, LiveModes.Free);
        HttpClient coach = Client(server, box.Coach);
        ScreenPairingResponse screen = await ReadAsync(await server.CreateClient().PostAsync(new Uri("/v1/tv", UriKind.Relative), null), ContractsJsonContext.Default.ScreenPairingResponse);

        HttpResponseMessage wrong = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/live/{opened.Id}/screens", new PairScreenRequest("2222-2222"), ContractsJsonContext.Default.PairScreenRequest);
        ScreenResponse paired = await ReadAsync(await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/live/{opened.Id}/screens", new PairScreenRequest(screen.Code), ContractsJsonContext.Default.PairScreenRequest), ContractsJsonContext.Default.ScreenResponse);
        HttpResponseMessage reused = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/live/{opened.Id}/screens", new PairScreenRequest(screen.Code), ContractsJsonContext.Default.PairScreenRequest);
        HttpResponseMessage disconnected = await coach.DeleteAsync(new Uri($"/v1/boxes/{box.Id}/live/{opened.Id}/screens/{paired.Id}", UriKind.Relative));
        HttpResponseMessage afterwards = await ScreenResponseAsync(server, screen.Token);
        HttpResponseMessage noToken = await server.CreateClient().GetAsync(new Uri("/v1/tv", UriKind.Relative));

        Assert.Equal(ErrorCodes.InvalidCode, await ApiClient.CodeOfAsync(wrong));
        Assert.Equal(ErrorCodes.InvalidCode, await ApiClient.CodeOfAsync(reused));
        Assert.Equal(HttpStatusCode.NoContent, disconnected.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, afterwards.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, noToken.StatusCode);
    }

    [Fact]
    public async Task TheCoachSeesWhoIsInsideBeforeTheyTrain_AndAPairedScreen_MovesOnToTheBoxsNextDirecto()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateWodAsync(server, box);
        HttpClient coach = Client(server, box.Coach);
        LiveSnapshotResponse first = await OpenAsync(server, box, wod.Id, LiveModes.Free);
        (await Client(server, box.Athlete).PostAsync(new Uri($"/v1/live/{first.Id}/join", UriKind.Relative), null)).EnsureSuccessStatusCode();
        ScreenPairingResponse screen = await ReadAsync(await server.CreateClient().PostAsync(new Uri("/v1/tv", UriKind.Relative), null), ContractsJsonContext.Default.ScreenPairingResponse);
        (await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/live/{first.Id}/screens", new PairScreenRequest(screen.Code), ContractsJsonContext.Default.PairScreenRequest)).EnsureSuccessStatusCode();

        LiveSnapshotResponse coachView = (await coach.GetFromJsonAsync($"/v1/boxes/{box.Id}/live/{first.Id}", ContractsJsonContext.Default.LiveSnapshotResponse))!;
        ScreenStateResponse onScreen = await ScreenAsync(server, screen.Token);
        (await coach.PostAsync(new Uri($"/v1/boxes/{box.Id}/live/{first.Id}/close", UriKind.Relative), null)).EnsureSuccessStatusCode();
        ScreenStateResponse afterClosing = await ScreenAsync(server, screen.Token);
        LiveSnapshotResponse second = await OpenAsync(server, box, wod.Id, LiveModes.Free);
        ScreenStateResponse followed = await ScreenAsync(server, screen.Token);

        Assert.Empty(coachView.Athletes);
        LiveHeatEntryResponse inside = Assert.Single(coachView.Inside!);
        Assert.NotNull(inside.UserId);
        Assert.Empty(onScreen.Live!.Inside!);
        Assert.Equal(LivePhases.Closed, afterClosing.Live!.Phase);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Single(second.Screens);
        Assert.Equal((second.Id, LivePhases.Waiting), (followed.Live!.Id, followed.Live.Phase));
    }

    [Fact]
    public async Task Quick_CreatesAnExtraWodOpenFromNow_AndItsDirecto_AndASecondOpenGivesTheSameDirecto()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        HttpClient coach = Client(server, box.Coach);

        LiveSnapshotResponse quick = await ReadAsync(
            await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/live/quick", new QuickLiveRequest(TwoK(s_today) with { Title = "Minicompeti" }, LiveModes.Heats, 6), ContractsJsonContext.Default.QuickLiveRequest),
            ContractsJsonContext.Default.LiveSnapshotResponse);
        LiveSnapshotResponse again = await OpenAsync(server, box, quick.Wod.Id, LiveModes.Free);
        IReadOnlyList<WodResponse> open = (await coach.GetFromJsonAsync($"/v1/boxes/{box.Id}/wods/open", ContractsJsonContext.Default.IReadOnlyListWodResponse))!;
        HttpResponseMessage badMode = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/live", new OpenLiveRequest(quick.Wod.Id, "sprint"), ContractsJsonContext.Default.OpenLiveRequest);
        HttpResponseMessage tooManyLanes = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/live", new OpenLiveRequest(quick.Wod.Id, LiveModes.Heats, 13), ContractsJsonContext.Default.OpenLiveRequest);

        Assert.Equal((LiveModes.Heats, 6, "Minicompeti"), (quick.Mode, quick.Lanes, quick.Wod.Title));
        WodResponse extra = Assert.Single(open);
        Assert.Equal((quick.Wod.Id, WodKinds.Extra), (extra.Id, extra.Kind));
        Assert.Equal(quick.Id, again.Id);
        Assert.Equal(ErrorCodes.InvalidLive, await ApiClient.CodeOfAsync(badMode));
        Assert.Equal(ErrorCodes.InvalidLive, await ApiClient.CodeOfAsync(tooManyLanes));
    }

    [Fact]
    public async Task TheScreenPage_IsServed_WithAPolicyThatLetsItRunOnlyItsOwnScript()
    {
        using ServerFactory server = new();
        using HttpClient client = server.CreateClient();

        HttpResponseMessage page = await client.GetAsync(new Uri("/tv", UriKind.Relative));
        HttpResponseMessage script = await client.GetAsync(new Uri("/tv/tv.js", UriKind.Relative));
        HttpResponseMessage pictograms = await client.GetAsync(new Uri("/tv/moves.js", UriKind.Relative));
        HttpResponseMessage poses = await client.GetAsync(new Uri("/tv/moves.json", UriKind.Relative));
        HttpResponseMessage api = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("text/html", page.Content.Headers.ContentType!.MediaType);
        Assert.Contains("/tv/tv.js", await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        string policy = string.Join(';', page.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("script-src 'self'", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe", policy, StringComparison.Ordinal);
        Assert.Equal("text/javascript", script.Content.Headers.ContentType!.MediaType);
        Assert.Equal("text/javascript", pictograms.Content.Headers.ContentType!.MediaType);
        Assert.Equal("application/json", poses.Content.Headers.ContentType!.MediaType);
        using (JsonDocument moves = JsonDocument.Parse(await poses.Content.ReadAsStringAsync()))
        {
            Assert.True(moves.RootElement.GetProperty("moves").TryGetProperty("generic", out _));
        }

        Assert.Equal("default-src 'none'; frame-ancestors 'none'", string.Join(';', api.Headers.GetValues("Content-Security-Policy")));
    }

    private static LiveSampleRequest Sample(int meters)
        => new(true, false, ResultMachines.Row, 0, 1, null, 4_000, meters, 1, 118_000, 180, 30, 140, 3, 0.01, false);

    private static Task<HttpResponseMessage> SampleAsync(HttpClient client, Guid sessionId, LiveSampleRequest sample)
        => client.PostAsJsonAsync($"/v1/live/{sessionId}/samples", sample, ContractsJsonContext.Default.LiveSampleRequest);

    private static async Task<LiveSnapshotResponse> OpenAsync(ServerFactory server, Box box, Guid wodId, string mode)
        => await ReadAsync(
            await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/live", new OpenLiveRequest(wodId, mode), ContractsJsonContext.Default.OpenLiveRequest),
            ContractsJsonContext.Default.LiveSnapshotResponse);

    private static async Task<WodResponse> CreateWodAsync(ServerFactory server, Box box)
        => await ReadAsync(
            await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", TwoK(s_today), ContractsJsonContext.Default.WodRequest),
            ContractsJsonContext.Default.WodResponse);

    private static async Task<ScreenStateResponse> ScreenAsync(ServerFactory server, string token)
        => await ReadAsync(await ScreenResponseAsync(server, token), ContractsJsonContext.Default.ScreenStateResponse);

    private static Task<HttpResponseMessage> ScreenResponseAsync(ServerFactory server, string token)
    {
        HttpClient client = server.CreateClient();
        client.DefaultRequestHeaders.Add("X-Screen-Token", token);
        return client.GetAsync(new Uri("/v1/tv", UriKind.Relative));
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.RequestMessage?.RequestUri} answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync(type))!;
    }

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);

    /// <summary>A box with its manager, a coach and an athlete, past their temporary passwords, on a clock in the middle of its day.</summary>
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
