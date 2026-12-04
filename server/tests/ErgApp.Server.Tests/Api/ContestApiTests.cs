using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Contests;
using ErgApp.Contracts.V1.Inbox;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Server.Tests.Api;

public sealed class ContestApiTests
{
    private static ContestRequest Duel(DateTimeOffset opens, DateTimeOffset closes) => new("Duelo 2k", "El que pierde invita", ResultScorings.ForTime, false, null,
        [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 2000)], opens, closes);

    [Fact]
    public async Task AFriendJoinsWithTheCode_AndOnlyThoseInItSeeIt()
    {
        using ServerFactory server = new();
        Friends friends = await Friends.CreateAsync(server);
        ContestResponse duel = await CreateAsync(server, friends.Ana);

        HttpResponseMessage strangerSees = await Client(server, friends.Bea).GetAsync(new Uri($"/v1/contests/{duel.Id}", UriKind.Relative));
        HttpResponseMessage wrongCode = await Client(server, friends.Bea).PostAsJsonAsync("/v1/contests/join", new JoinContestRequest("AAAA-AAAA"), ContractsJsonContext.Default.JoinContestRequest);
        string typed = $"{duel.Code[..4].ToLowerInvariant()} - {duel.Code[4..]}";
        HttpResponseMessage joined = await Client(server, friends.Bea).PostAsJsonAsync("/v1/contests/join", new JoinContestRequest(typed), ContractsJsonContext.Default.JoinContestRequest);
        IReadOnlyList<ContestResponse>? beas = await Client(server, friends.Bea).GetFromJsonAsync("/v1/contests", ContractsJsonContext.Default.IReadOnlyListContestResponse);
        HttpResponseMessage anonymous = await server.CreateClient().GetAsync(new Uri("/v1/contests", UriKind.Relative));

        Assert.Equal(8, duel.Code.Length);
        Assert.True(duel.IsMine);
        Assert.Equal(HttpStatusCode.NotFound, strangerSees.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, wrongCode.StatusCode);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        NoticesPageResponse anasInbox = (await Client(server, friends.Ana).GetFromJsonAsync("/v1/me/notices", ContractsJsonContext.Default.NoticesPageResponse))!;
        NoticeResponse joinedNotice = Assert.Single(anasInbox.Items);
        Assert.Equal((NoticeKinds.ContestJoined, "Bea", duel.Title, (Guid?)duel.Id), (joinedNotice.Kind, joinedNotice.Actor, joinedNotice.Title, joinedNotice.SubjectId));
        ContestResponse seen = Assert.Single(beas!);
        Assert.Equal((duel.Id, false, 2), (seen.Id, seen.IsMine, seen.MemberCount));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task OnlyItsCreator_ChangesOrRemovesIt()
    {
        using ServerFactory server = new();
        Friends friends = await Friends.CreateAsync(server);
        DateTimeOffset opens = DateTimeOffset.UtcNow.AddHours(-1);
        ContestResponse duel = await CreateAsync(server, friends.Ana, opens);
        await JoinAsync(server, friends.Bea, duel.Code);

        HttpResponseMessage beaChanges = await Client(server, friends.Bea).PutAsJsonAsync($"/v1/contests/{duel.Id}", Duel(opens, opens.AddDays(2)) with { Title = "Mío" }, ContractsJsonContext.Default.ContestRequest);
        HttpResponseMessage beaRemoves = await Client(server, friends.Bea).DeleteAsync(new Uri($"/v1/contests/{duel.Id}", UriKind.Relative));
        HttpResponseMessage anaChanges = await Client(server, friends.Ana).PutAsJsonAsync($"/v1/contests/{duel.Id}", Duel(opens, opens.AddDays(2)) with { Title = "Duelo 2k, revancha" }, ContractsJsonContext.Default.ContestRequest);

        Assert.Equal(HttpStatusCode.Forbidden, beaChanges.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, beaRemoves.StatusCode);
        Assert.Equal(HttpStatusCode.OK, anaChanges.StatusCode);
    }

    [Fact]
    public async Task OnlyMonitorResults_ThatFollowTheWorkout_WhileOpen_CountInTheRanking()
    {
        using ServerFactory server = new();
        Friends friends = await Friends.CreateAsync(server);
        DateTimeOffset opens = DateTimeOffset.UtcNow.AddHours(-2);
        ContestResponse duel = await CreateAsync(server, friends.Ana, opens);
        await JoinAsync(server, friends.Bea, duel.Code);

        HttpResponseMessage anas = await Upload(server, friends.Ana, Result(duel.Id, opens.AddMinutes(10), 450));
        HttpResponseMessage beas = await Upload(server, friends.Bea, Result(duel.Id, opens.AddMinutes(20), 440));
        HttpResponseMessage typedIn = await Upload(server, friends.Bea, Result(duel.Id, opens.AddMinutes(30), 400) with { Origin = ResultOrigins.Manual });
        HttpResponseMessage otherWorkout = await Upload(server, friends.Bea, Result(duel.Id, opens.AddMinutes(40), 400, meters: 1000));
        HttpResponseMessage beforeOpening = await Upload(server, friends.Bea, Result(duel.Id, opens.AddMinutes(-30), 400));
        HttpResponseMessage stranger = await Upload(server, friends.Carla, Result(duel.Id, opens.AddMinutes(10), 380));
        ContestRankingResponse? ranking = await Client(server, friends.Ana).GetFromJsonAsync($"/v1/contests/{duel.Id}/ranking", ContractsJsonContext.Default.ContestRankingResponse);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (anas.StatusCode, beas.StatusCode));
        Assert.Contains("contest_manual", await typedIn.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("contest_plan", await otherWorkout.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("contest_closed", await beforeOpening.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("\"contest\"", await stranger.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal([("Bea", 440_000), ("Ana", 450_000)], ranking!.Rows.Select(row => (row.DisplayName, row.TotalTimeMs)));
        Assert.Equal(2, ranking.Mine!.Position);
        Assert.Empty(ranking.Waiting);
        HttpResponseMessage liked = await Client(server, friends.Ana).PutAsync(new Uri($"/v1/results/{ranking.Rows[0].ResultId}/like", UriKind.Relative), null);
        HttpResponseMessage strangerLikes = await Client(server, friends.Carla).PutAsync(new Uri($"/v1/results/{ranking.Rows[0].ResultId}/like", UriKind.Relative), null);
        ContestRankingResponse? afterLike = await Client(server, friends.Bea).GetFromJsonAsync($"/v1/contests/{duel.Id}/ranking", ContractsJsonContext.Default.ContestRankingResponse);
        Assert.Equal(HttpStatusCode.NoContent, liked.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, strangerLikes.StatusCode);
        Assert.Equal(1, afterLike!.Mine!.Likes);
    }

    [Fact]
    public async Task OnceSomebodyDidIt_TheWorkoutIsFrozen_ButItCanCloseLater()
    {
        using ServerFactory server = new();
        Friends friends = await Friends.CreateAsync(server);
        DateTimeOffset opens = DateTimeOffset.UtcNow.AddHours(-1);
        ContestResponse duel = await CreateAsync(server, friends.Ana, opens);
        await Upload(server, friends.Ana, Result(duel.Id, opens.AddMinutes(10), 450));
        HttpClient ana = Client(server, friends.Ana);

        HttpResponseMessage newWorkout = await ana.PutAsJsonAsync($"/v1/contests/{duel.Id}", Duel(opens, opens.AddDays(1)) with { Segments = [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 5000)] }, ContractsJsonContext.Default.ContestRequest);
        HttpResponseMessage oneAttempt = await ana.PutAsJsonAsync($"/v1/contests/{duel.Id}", Duel(opens, opens.AddDays(1)) with { Attempts = WodAttemptRules.First }, ContractsJsonContext.Default.ContestRequest);
        HttpResponseMessage closesSooner = await ana.PutAsJsonAsync($"/v1/contests/{duel.Id}", Duel(opens, opens.AddHours(2)), ContractsJsonContext.Default.ContestRequest);
        HttpResponseMessage closesLater = await ana.PutAsJsonAsync($"/v1/contests/{duel.Id}", Duel(opens, opens.AddDays(3)), ContractsJsonContext.Default.ContestRequest);

        Assert.Equal(ErrorCodes.ContestHasResults, await ApiClient.CodeOfAsync(newWorkout));
        Assert.Equal(ErrorCodes.ContestHasResults, await ApiClient.CodeOfAsync(oneAttempt));
        Assert.Equal(ErrorCodes.ContestHasResults, await ApiClient.CodeOfAsync(closesSooner));
        Assert.Equal(HttpStatusCode.OK, closesLater.StatusCode);
    }

    [Fact]
    public async Task LeavingOrRemovingIt_KeepsTheResults_OutsideTheContest()
    {
        using ServerFactory server = new();
        Friends friends = await Friends.CreateAsync(server);
        DateTimeOffset opens = DateTimeOffset.UtcNow.AddHours(-1);
        ContestResponse duel = await CreateAsync(server, friends.Ana, opens);
        await JoinAsync(server, friends.Bea, duel.Code);
        UploadResultRequest beas = Result(duel.Id, opens.AddMinutes(10), 440);
        await Upload(server, friends.Bea, beas);
        UploadResultRequest anas = Result(duel.Id, opens.AddMinutes(15), 450);
        await Upload(server, friends.Ana, anas);

        HttpResponseMessage creatorLeaves = await Client(server, friends.Ana).PostAsync(new Uri($"/v1/contests/{duel.Id}/leave", UriKind.Relative), null);
        HttpResponseMessage beaLeaves = await Client(server, friends.Bea).PostAsync(new Uri($"/v1/contests/{duel.Id}/leave", UriKind.Relative), null);
        ContestRankingResponse? afterLeaving = await Client(server, friends.Ana).GetFromJsonAsync($"/v1/contests/{duel.Id}/ranking", ContractsJsonContext.Default.ContestRankingResponse);
        HttpResponseMessage removed = await Client(server, friends.Ana).DeleteAsync(new Uri($"/v1/contests/{duel.Id}", UriKind.Relative));
        HttpResponseMessage beasResult = await Client(server, friends.Bea).GetAsync(new Uri($"/v1/results/{beas.Id}", UriKind.Relative));
        HttpResponseMessage anasResult = await Client(server, friends.Ana).GetAsync(new Uri($"/v1/results/{anas.Id}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Forbidden, creatorLeaves.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, beaLeaves.StatusCode);
        Assert.Equal("Ana", Assert.Single(afterLeaving!.Rows).DisplayName);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (beasResult.StatusCode, anasResult.StatusCode));
    }

    [Fact]
    public async Task AClosedContest_TakesNobodyNew_AndABadWindowIsRefused()
    {
        FakeTimeProvider clock = new(DateTimeOffset.UtcNow);
        using ServerFactory server = new(clock: clock);
        Friends friends = await Friends.CreateAsync(server);
        DateTimeOffset now = clock.GetUtcNow();
        ContestResponse duel = await CreateAsync(server, friends.Ana, now.AddMinutes(-30), now.AddMinutes(1));
        HttpResponseMessage tooShort = await Client(server, friends.Ana).PostAsJsonAsync("/v1/contests", Duel(now, now.AddMinutes(5)), ContractsJsonContext.Default.ContestRequest);
        HttpResponseMessage alreadyOver = await Client(server, friends.Ana).PostAsJsonAsync("/v1/contests", Duel(now.AddDays(-2), now.AddDays(-1)), ContractsJsonContext.Default.ContestRequest);
        clock.Advance(TimeSpan.FromMinutes(2));

        HttpResponseMessage late = await Client(server, friends.Bea).PostAsJsonAsync("/v1/contests/join", new JoinContestRequest(duel.Code), ContractsJsonContext.Default.JoinContestRequest);

        Assert.Contains("window", await tooShort.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("window", await alreadyOver.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(ErrorCodes.ContestClosed, await ApiClient.CodeOfAsync(late));
    }

    private static ShareWorkoutRequest Shared() => new("Ladder <3", null, ResultScorings.ForTime, false, null,
        [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 2000)]);

    [Fact]
    public async Task ASharedWorkout_OnlyItsLinkLetsPeopleIn_AndOnlyItsCreatorSeesAndRenewsIt()
    {
        FakeTimeProvider clock = new(DateTimeOffset.UtcNow);
        using ServerFactory server = new(clock: clock);
        Friends friends = await Friends.CreateAsync(server);
        DateTimeOffset now = clock.GetUtcNow();

        HttpResponseMessage created = await Client(server, friends.Ana).PostAsJsonAsync("/v1/contests/share", Shared(), ContractsJsonContext.Default.ShareWorkoutRequest);
        ContestResponse shared = (await created.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ContestResponse))!;
        string invite = shared.Invite!;
        HttpResponseMessage page = await server.CreateClient().GetAsync(new Uri($"/s/{invite.ToLowerInvariant()}", UriKind.Relative));
        string html = await page.Content.ReadAsStringAsync();
        HttpResponseMessage beaJoins = await JoinSharedAsync(server, friends.Bea, invite);
        ContestResponse asBea = (await beaJoins.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ContestResponse))!;
        HttpResponseMessage beaRenews = await Client(server, friends.Bea).PostAsync(new Uri($"/v1/contests/{shared.Id}/link", UriKind.Relative), null);
        HttpResponseMessage longer = await Client(server, friends.Ana).PutAsJsonAsync($"/v1/contests/{shared.Id}",
            Duel(shared.OpensAt, shared.ClosesAt.AddDays(3)) with { Title = shared.Title }, ContractsJsonContext.Default.ContestRequest);
        HttpResponseMessage renamed = await Client(server, friends.Ana).PutAsJsonAsync($"/v1/contests/{shared.Id}",
            Duel(shared.OpensAt, shared.ClosesAt) with { Title = "Ladder" }, ContractsJsonContext.Default.ContestRequest);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal((true, string.Empty, 12, WodAttemptRules.Best), (shared.IsShared, shared.Code, invite.Length, shared.Attempts));
        Assert.Equal(now.AddDays(7), shared.ClosesAt, TimeSpan.FromSeconds(2));
        Assert.Equal(now.AddHours(24), shared.InviteExpiresAt!.Value, TimeSpan.FromSeconds(2));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Ladder &lt;3", html, StringComparison.Ordinal);
        Assert.Contains($"intent://share/{invite}", html, StringComparison.Ordinal);
        Assert.Contains("style-src 'unsafe-inline'", page.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, beaJoins.StatusCode);
        Assert.Equal((null, 2), (asBea.Invite, asBea.MemberCount));
        Assert.Equal(HttpStatusCode.Forbidden, beaRenews.StatusCode);
        Assert.Equal(ErrorCodes.InvalidContest, await ApiClient.CodeOfAsync(longer));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
    }

    [Fact]
    public async Task ASharedWorkoutsLink_RunsOutInADay_AndTheCreatorsNewOneReplacesIt_WhileTheWeekLasts()
    {
        FakeTimeProvider clock = new(DateTimeOffset.UtcNow);
        using ServerFactory server = new(new Dictionary<string, string?> { ["Tokens:AccessTokenLifetime"] = "10.00:00:00" }, clock);
        Friends friends = await Friends.CreateAsync(server);
        ContestResponse shared = (await (await Client(server, friends.Ana).PostAsJsonAsync("/v1/contests/share", Shared(), ContractsJsonContext.Default.ShareWorkoutRequest))
            .Content.ReadFromJsonAsync(ContractsJsonContext.Default.ContestResponse))!;
        clock.Advance(TimeSpan.FromHours(25));

        HttpResponseMessage late = await JoinSharedAsync(server, friends.Bea, shared.Invite!);
        HttpResponseMessage gonePage = await server.CreateClient().GetAsync(new Uri($"/s/{shared.Invite}", UriKind.Relative));
        ContestResponse? mine = (await Client(server, friends.Ana).GetFromJsonAsync("/v1/contests", ContractsJsonContext.Default.IReadOnlyListContestResponse))!.Single();
        HttpResponseMessage renewed = await Client(server, friends.Ana).PostAsync(new Uri($"/v1/contests/{shared.Id}/link", UriKind.Relative), null);
        ContestResponse fresh = (await renewed.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ContestResponse))!;
        HttpResponseMessage oldLink = await JoinSharedAsync(server, friends.Carla, shared.Invite!);
        HttpResponseMessage newLink = await JoinSharedAsync(server, friends.Bea, fresh.Invite!);
        HttpResponseMessage byCode = await Client(server, friends.Carla).PostAsJsonAsync("/v1/contests/join", new JoinContestRequest(shared.Invite![..8]), ContractsJsonContext.Default.JoinContestRequest);
        clock.Advance(TimeSpan.FromDays(7));
        HttpResponseMessage afterTheWeek = await Client(server, friends.Ana).PostAsync(new Uri($"/v1/contests/{shared.Id}/link", UriKind.Relative), null);

        Assert.Equal(ErrorCodes.ContestClosed, await ApiClient.CodeOfAsync(late));
        Assert.Equal(HttpStatusCode.NotFound, gonePage.StatusCode);
        Assert.Contains("ya no sirve", await gonePage.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Null(mine!.Invite);
        Assert.NotEqual(shared.Invite, fresh.Invite);
        Assert.Equal(HttpStatusCode.NotFound, oldLink.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLink.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, byCode.StatusCode);
        Assert.Equal(ErrorCodes.ContestClosed, await ApiClient.CodeOfAsync(afterTheWeek));
    }

    private static Task<HttpResponseMessage> JoinSharedAsync(ServerFactory server, string token, string invite)
        => Client(server, token).PostAsJsonAsync("/v1/contests/join-shared", new JoinSharedRequest(invite), ContractsJsonContext.Default.JoinSharedRequest);

    private static UploadResultRequest Result(Guid contestId, DateTimeOffset at, int seconds, int meters = 2000)
        => new(Guid.NewGuid(), null, "Duelo 2k", ResultOrigins.Monitor, ResultScorings.ForTime, false, 1, false, at,
            [new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, meters, at, seconds * 1000, meters, 200, 28, 250)], ContestId: contestId);

    private static async Task<ContestResponse> CreateAsync(ServerFactory server, string token, DateTimeOffset? opens = null, DateTimeOffset? closes = null)
    {
        DateTimeOffset from = opens ?? DateTimeOffset.UtcNow.AddHours(-1);
        HttpResponseMessage created = await Client(server, token).PostAsJsonAsync("/v1/contests", Duel(from, closes ?? from.AddDays(1)), ContractsJsonContext.Default.ContestRequest);
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ContestResponse))!;
    }

    private static async Task JoinAsync(ServerFactory server, string token, string code)
        => (await Client(server, token).PostAsJsonAsync("/v1/contests/join", new JoinContestRequest(code), ContractsJsonContext.Default.JoinContestRequest)).EnsureSuccessStatusCode();

    private static Task<HttpResponseMessage> Upload(ServerFactory server, string token, UploadResultRequest result)
        => Client(server, token).PostAsJsonAsync("/v1/results", result, ContractsJsonContext.Default.UploadResultRequest);

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);

    /// <summary>Three people with an account, Ana, Bea and Carla; a contest does not need them to share a box.</summary>
    private sealed record Friends(string Ana, string Bea, string Carla)
    {
        public static async Task<Friends> CreateAsync(ServerFactory server)
        {
            (Guid boxId, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
            return new Friends(
                await PersonAsync(server, boxId, admin.AccessToken, "ana@box.com", "Ana"),
                await PersonAsync(server, boxId, admin.AccessToken, "bea@box.com", "Bea"),
                await PersonAsync(server, boxId, admin.AccessToken, "carla@box.com", "Carla"));
        }

        private static async Task<string> PersonAsync(ServerFactory server, Guid boxId, string adminToken, string email, string name)
        {
            using HttpClient client = server.CreateClient().WithToken(adminToken);
            HttpResponseMessage response = await client.PostAsJsonAsync($"/v1/boxes/{boxId}/members", new CreateMemberRequest(email, name, false, false), ContractsJsonContext.Default.CreateMemberRequest);
            CreatedMemberResponse created = (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.CreatedMemberResponse))!;
            return (await server.FirstSignInAsync(email, created.TemporaryPassword!)).AccessToken;
        }
    }
}
