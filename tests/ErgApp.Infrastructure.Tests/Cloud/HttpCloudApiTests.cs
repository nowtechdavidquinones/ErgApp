using System.Net;
using System.Text;

using ErgApp.Application.Cloud;
using ErgApp.Infrastructure.Cloud;

namespace ErgApp.Infrastructure.Tests.Cloud;

public sealed class HttpCloudApiTests
{
    private static readonly Uri s_server = new("https://box.splitbox.com/api/");

    [Fact]
    public async Task SignIn_PostsToTheServersPath_AndReadsTheTokens()
    {
        using ScriptedHandler handler = new(HttpStatusCode.OK, """{"accessToken":"a","accessTokenExpiresAt":"2026-12-01T18:15:00Z","refreshToken":"r","sessionId":"6a1f5f55-8a8e-4a50-9d0c-6c2a7f0f0b11","mustChangePassword":true}""");
        using HttpClient http = new(handler);

        CloudTokens tokens = await new HttpCloudApi(http).SignInAsync(s_server, "ana@box.com", "buena", "Pixel", CancellationToken.None);

        Assert.Equal(new Uri("https://box.splitbox.com/api/v1/auth/sign-in"), handler.Request!.RequestUri);
        Assert.Contains("\"email\":\"ana@box.com\"", handler.Body, StringComparison.Ordinal);
        Assert.Equal(("a", "r", true), (tokens.AccessToken, tokens.RefreshToken, tokens.MustChangePassword));
    }

    [Fact]
    public async Task Me_SendsTheToken_AndAnySuspensionMarksTheBox()
    {
        using ScriptedHandler handler = new(HttpStatusCode.OK, """{"id":"6a1f5f55-8a8e-4a50-9d0c-6c2a7f0f0b11","email":"ana@box.com","displayName":"Ana","mustChangePassword":false,"isPlatformAdmin":false,"boxes":[{"boxId":"7b1f5f55-8a8e-4a50-9d0c-6c2a7f0f0b11","name":"Splitbox","canManage":false,"isCoach":true,"isSuspended":false,"boxIsSuspended":true}]}""");
        using HttpClient http = new(handler);

        CloudAccount account = await new HttpCloudApi(http).MeAsync(s_server, "a", CancellationToken.None);

        Assert.Equal("Bearer a", handler.Request!.Headers.Authorization!.ToString());
        Assert.True(Assert.Single(account.Boxes).IsSuspended);
    }

    [Fact]
    public async Task AddingAMember_ReadsTheTemporaryPasswordShownOnce()
    {
        Guid box = Guid.NewGuid();
        using ScriptedHandler handler = new(HttpStatusCode.Created, """{"userId":"6a1f5f55-8a8e-4a50-9d0c-6c2a7f0f0b11","email":"marta@box.com","temporaryPassword":"tmp-123"}""");
        using HttpClient http = new(handler);

        CloudNewMember member = await new HttpCloudApi(http).AddMemberAsync(s_server, "a", box, "marta@box.com", "Marta", false, true, CancellationToken.None);

        Assert.Equal((HttpMethod.Post, new Uri($"https://box.splitbox.com/api/v1/boxes/{box}/members")), (handler.Request!.Method, handler.Request.RequestUri));
        Assert.Contains("\"isCoach\":true", handler.Body, StringComparison.Ordinal);
        Assert.Equal("tmp-123", member.TemporaryPassword);
    }

    [Fact]
    public async Task APlatformAdmin_FindsAnAccountByEmail_AndEveryActionCarriesItsReason()
    {
        using ScriptedHandler found = new(HttpStatusCode.OK, """{"id":"6a1f5f55-8a8e-4a50-9d0c-6c2a7f0f0b11","email":"ana+box@box.com","displayName":"Ana","isBlocked":true,"isPlatformAdmin":false,"lockedUntil":null,"createdAt":"2026-12-01T10:00:00Z"}""");
        using HttpClient http = new(found);
        CloudPlatformAccount account = await new HttpCloudApi(http).FindAccountAsync(s_server, "a", "ana+box@box.com", CancellationToken.None);
        using ScriptedHandler blocked = new(HttpStatusCode.NoContent, string.Empty);
        using HttpClient other = new(blocked);
        await new HttpCloudApi(other).BlockAsync(s_server, "a", account.Id, block: false, "Lo pide por correo", CancellationToken.None);

        Assert.Equal("?email=ana%2Bbox%40box.com", found.Request!.RequestUri!.Query);
        Assert.True(account.IsBlocked);
        Assert.Equal($"/api/v1/platform/accounts/{account.Id}/unblock", blocked.Request!.RequestUri!.AbsolutePath);
        Assert.Contains("\"reason\":\"Lo pide por correo\"", blocked.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCopiesDestination_ComesWithoutItsSecret_AndIsSavedWithTheReason()
    {
        const string Saved = """{"enabled":true,"destination":"webdav","address":"https://nube.example.com/dav","user":"copias","hasSecret":true,"path":"splitbox","region":null,"keepDays":30,"updatedAt":"2026-12-02T08:00:00Z","lastAttemptAt":"2026-12-02T03:30:00Z","lastSuccessAt":"2026-12-02T03:30:00Z","lastMessage":"ok","lastBytes":123456}""";
        using ScriptedHandler handler = new(HttpStatusCode.OK, Saved);
        using HttpClient http = new(handler);
        HttpCloudApi api = new(http);

        CloudBackupSettings read = await api.BackupSettingsAsync(s_server, "a", CancellationToken.None);
        CloudBackupSettings saved = await api.SaveBackupSettingsAsync(
            s_server, "a", new CloudBackupDraft(true, "webdav", "https://nube.example.com/dav", "copias", Secret: null, "splitbox", Region: null, 30), "Nube nueva", CancellationToken.None);

        Assert.Equal(("webdav", true, 30, 123456L), (read.Destination, read.HasSecret, read.KeepDays, read.LastBytes));
        Assert.True(saved.Enabled);
        Assert.Equal(HttpMethod.Put, handler.Request!.Method);
        Assert.Equal("/api/v1/platform/backup", handler.Request.RequestUri!.AbsolutePath);
        Assert.Contains("\"reason\":\"Nube nueva\"", handler.Body, StringComparison.Ordinal);
        Assert.Contains("\"secret\":null", handler.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePhonesPushToken_GoesToItsSession_AndCanBeTakenAway()
    {
        using ScriptedHandler handler = new(HttpStatusCode.NoContent, string.Empty);
        using HttpClient http = new(handler);
        HttpCloudApi api = new(http);

        await api.RegisterPushAsync(s_server, "a", "fcm-1:APA91b", "android", "ca", CancellationToken.None);
        (HttpMethod method, string path, string body) registered = (handler.Request!.Method, handler.Request.RequestUri!.AbsolutePath, handler.Body);
        await api.ForgetPushAsync(s_server, "a", CancellationToken.None);

        Assert.Equal((HttpMethod.Put, "/api/v1/me/push"), (registered.method, registered.path));
        Assert.Equal("""{"token":"fcm-1:APA91b","platform":"android","language":"ca"}""", registered.body);
        Assert.Equal((HttpMethod.Post, "/api/v1/me/push/delete"), (handler.Request!.Method, handler.Request.RequestUri!.AbsolutePath));
    }

    [Fact]
    public async Task SuspendingAndReactivating_GoToTheirOwnPaths()
    {
        Guid box = Guid.NewGuid();
        Guid user = Guid.NewGuid();
        using ScriptedHandler handler = new(HttpStatusCode.NoContent, string.Empty);
        using HttpClient http = new(handler);
        HttpCloudApi api = new(http);

        await api.SuspendAsync(s_server, "a", box, user, suspend: true, CancellationToken.None);
        string suspended = handler.Request!.RequestUri!.AbsolutePath;
        await api.SuspendAsync(s_server, "a", box, user, suspend: false, CancellationToken.None);

        Assert.Equal($"/api/v1/boxes/{box}/members/{user}/suspend", suspended);
        Assert.Equal($"/api/v1/boxes/{box}/members/{user}/reactivate", handler.Request!.RequestUri!.AbsolutePath);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"code":"invalid_credentials"}""", CloudFailure.Unauthorized, "invalid_credentials")]
    [InlineData(HttpStatusCode.Unauthorized, "", CloudFailure.Unauthorized, null)]
    [InlineData(HttpStatusCode.Forbidden, """{"code":"blocked"}""", CloudFailure.Rejected, "blocked")]
    [InlineData(HttpStatusCode.BadGateway, "<html>", CloudFailure.Unreachable, null)]
    [InlineData(HttpStatusCode.TooManyRequests, "", CloudFailure.Unreachable, null)]
    public async Task ARefusal_SaysWhatKindItIs_WithTheServersCode(HttpStatusCode status, string body, CloudFailure failure, string? code)
    {
        using ScriptedHandler handler = new(status, body);
        using HttpClient http = new(handler);

        CloudApiException exception = await Assert.ThrowsAsync<CloudApiException>(() => new HttpCloudApi(http).RefreshAsync(s_server, "r", CancellationToken.None));

        Assert.Equal((failure, code), (exception.Failure, exception.Code));
    }

    [Fact]
    public async Task TheBoxsResults_ComeAPageAtATime_WithWhatIsSpecialAboutEach_AndACoachArchivesOrGivesOneAway()
    {
        Guid box = Guid.NewGuid();
        Guid result = Guid.NewGuid();
        Guid luis = Guid.NewGuid();
        DateTimeOffset before = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
        using ScriptedHandler page = new(HttpStatusCode.OK, $$"""{"items":[{"id":"{{result}}","userId":"6a1f5f55-8a8e-4a50-9d0c-6c2a7f0f0b11","displayName":"Ana","boxId":"{{box}}","name":"Escalera","origin":"manual","scoring":"for_time","startedAt":"2026-12-01T17:00:00Z","isFinished":true,"totalTimeMs":400000,"totalMeters":2000,"totalCalories":90,"completedSegments":3,"plannedSegments":3,"partialWork":0,"review":"approved","hasPhoto":true,"wodId":null,"scaled":false,"hidden":true,"brokeRateCap":true,"archived":true}],"next":"2026-12-01T17:00:00Z"}""");
        using HttpClient http = new(page);

        CloudBoxResultsPage results = await new HttpCloudApi(http).BoxResultsAsync(s_server, "a", box, before, CancellationToken.None);
        using ScriptedHandler archived = new(HttpStatusCode.NoContent, string.Empty);
        using HttpClient archiving = new(archived);
        await new HttpCloudApi(archiving).ArchiveResultAsync(s_server, "a", box, result, archived: true, CancellationToken.None);
        using ScriptedHandler given = new(HttpStatusCode.NoContent, string.Empty);
        using HttpClient giving = new(given);
        await new HttpCloudApi(giving).TransferResultAsync(s_server, "a", box, result, luis, CancellationToken.None);

        Assert.StartsWith($"https://box.splitbox.com/api/v1/boxes/{box}/results?take=50&before=2026-12-01T18", page.Request!.RequestUri!.ToString(), StringComparison.Ordinal);
        CloudBoxResult row = Assert.Single(results.Items);
        Assert.Equal((true, true, true, true, false), (row.IsManual, row.IsHidden, row.IsArchived, row.BrokeRateCap, row.IsDisqualified));
        Assert.NotNull(results.Next);
        Assert.Equal((HttpMethod.Put, $"https://box.splitbox.com/api/v1/boxes/{box}/results/{result}/archived", "{\"archived\":true}"), (archived.Request!.Method, archived.Request.RequestUri!.ToString(), archived.Body));
        Assert.Equal((HttpMethod.Put, $"https://box.splitbox.com/api/v1/boxes/{box}/results/{result}/athlete"), (given.Request!.Method, given.Request.RequestUri!.ToString()));
        Assert.Contains(luis.ToString(), given.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheGlobalEvents_ComeWithWhetherTheAthleteSignedUp_AndAGlobalChallengesRankingHasItsOwnAddress()
    {
        Guid challenge = Guid.NewGuid();
        using ScriptedHandler events = new(HttpStatusCode.OK, $$"""{"wods":[],"challenges":[{"id":"{{challenge}}","boxId":"00000000-0000-0000-0000-000000000000","name":"Diciembre 100 km","description":null,"firstDay":"2026-12-01","lastDay":"2026-12-31","metric":"meters","machines":["row"],"goal":100000,"hideRanking":false,"isGlobal":true,"isMember":true,"memberCount":42}]}""");
        using HttpClient http = new(events);
        CloudGlobalEvents listed = await new HttpCloudApi(http).GlobalEventsAsync(s_server, "a", CancellationToken.None);
        using ScriptedHandler ranking = new(HttpStatusCode.NotFound, """{"code":"not_found"}""");
        using HttpClient rankingHttp = new(ranking);

        await Assert.ThrowsAsync<CloudApiException>(() => new HttpCloudApi(rankingHttp).StandingAsync(s_server, "a", Guid.Empty, challenge, new CloudRankingFilter(AgeGroup: "30-39"), CancellationToken.None));

        CloudChallenge global = Assert.Single(listed.Challenges);
        Assert.Equal((true, true, 42), (global.IsGlobal, global.IsMember, global.MemberCount));
        Assert.Equal($"https://box.splitbox.com/api/v1/global/challenges/{challenge}/ranking?age=30-39", ranking.Request!.RequestUri!.ToString());
    }

    [Fact]
    public async Task TheBoxsLiveSessions_AreRead_AndASampleGoesToItsSession_WithTheAnswerOnTheServersClock()
    {
        Guid box = Guid.NewGuid();
        Guid session = Guid.NewGuid();
        using ScriptedHandler listed = new(HttpStatusCode.OK, $$"""[{"id":"{{session}}","wodId":"{{Guid.NewGuid()}}","wodTitle":"Regata","mode":"heats","phase":"heat_done","participants":9,"joined":true,"openedAt":"2026-12-03T17:00:00Z"}]""");
        using HttpClient http = new(listed);
        CloudLiveSession live = Assert.Single(await new HttpCloudApi(http).SessionsAsync(s_server, "a", box, CancellationToken.None));
        using ScriptedHandler sent = new(HttpStatusCode.OK, $$"""{"sessionId":"{{session}}","wodId":"{{live.WodId}}","mode":"heats","phase":"countdown","serverNow":"2026-12-03T18:00:02Z","startsAt":"2026-12-03T18:00:10Z","heat":2,"currentHeat":2,"myTurn":true,"ready":true,"falseStart":true}""");
        using HttpClient other = new(sent);

        CloudLiveState state = await new HttpCloudApi(other).SendAsync(s_server, "a", session, new CloudLiveSample(true, false, "row", 0, 1, null, 900, 4, 0, null, 120, 22, null, null, 0, false), CancellationToken.None);

        Assert.Equal(new Uri($"https://box.splitbox.com/api/v1/boxes/{box}/live"), listed.Request!.RequestUri);
        Assert.Equal((CloudLiveMode.Heats, CloudLivePhase.HeatDone, 9, true), (live.Mode, live.Phase, live.Participants, live.Joined));
        Assert.Equal((HttpMethod.Post, new Uri($"https://box.splitbox.com/api/v1/live/{session}/samples")), (sent.Request!.Method, sent.Request.RequestUri));
        Assert.Contains("\"machine\":\"row\"", sent.Body, StringComparison.Ordinal);
        Assert.Equal((CloudLivePhase.Countdown, 2, true, true), (state.Phase, state.Heat, state.MyTurn, state.FalseStart));
        Assert.Equal(TimeSpan.FromSeconds(8), state.StartsAt - state.ServerNow);
    }

    [Fact]
    public async Task ACoachsStep_GoesToItsOwnPath_AndTheSnapshotComesWithLanesHeatsAndScreens()
    {
        Guid box = Guid.NewGuid();
        Guid session = Guid.NewGuid();
        Guid ana = Guid.NewGuid();
        using ScriptedHandler handler = new(HttpStatusCode.OK, $$"""
            {"id":"{{session}}","mode":"heats","phase":"racing","view":"race","wod":{"id":"{{Guid.NewGuid()}}","title":"Regata","scoring":"for_time","segments":1,"closesAt":"2026-12-03T21:00:00Z","machines":["row"]},
             "serverNow":"2026-12-03T18:01:00Z","startsAt":"2026-12-03T18:00:10Z","currentHeat":1,"heatCount":2,"lanes":6,"participants":7,
             "athletes":[{"userId":"{{ana}}","name":"La Rayo","sex":"female","ageGroup":"30-39","heat":1,"lane":2,"position":1,"ready":true,"signal":true,"started":true,"finished":false,"falseStart":false,"overRateCap":false,"machine":"row","segmentIndex":0,"segmentCount":1,"station":null,"elapsedMs":50000,"meters":260,"calories":12,"paceMs":96000,"watts":390,"strokeRate":34,"heartRate":171,"heartZone":5,"progress":0.13,"gapMeters":null,"gapMs":null}],
             "heats":[{"number":1,"done":false,"athletes":[{"userId":"{{ana}}","name":"La Rayo","lane":2,"ready":true,"sex":"female","ageGroup":"30-39"}]},{"number":2,"done":false,"athletes":[]}],
             "lastHeat":null,"ranking":[],"rankingHidden":false,"screens":[{"id":"{{Guid.NewGuid()}}","pairedAt":"2026-12-03T17:50:00Z"}]}
            """);
        using HttpClient http = new(handler);

        CloudLiveSnapshot snapshot = await new HttpCloudApi(http).LiveStepAsync(s_server, "a", box, session, LiveSteps.Start, CancellationToken.None);

        Assert.Equal((HttpMethod.Post, new Uri($"https://box.splitbox.com/api/v1/boxes/{box}/live/{session}/start")), (handler.Request!.Method, handler.Request.RequestUri));
        Assert.Equal((CloudLiveMode.Heats, CloudLivePhase.Racing, "Regata", 2, 7), (snapshot.Mode, snapshot.Phase, snapshot.WodTitle, snapshot.HeatCount, snapshot.Participants));
        CloudLiveAthlete lane = Assert.Single(snapshot.Athletes);
        Assert.Equal((ana, 2, 1, 260, 96_000), (lane.UserId, lane.Lane, lane.Position, lane.Meters, lane.PaceMs));
        Assert.Equal(2, snapshot.Heats.Count);
        Assert.Single(snapshot.Screens);
        Assert.Empty(snapshot.Inside);
        await Assert.ThrowsAsync<ArgumentException>(() => new HttpCloudApi(http).LiveStepAsync(s_server, "a", box, session, "explode", CancellationToken.None));
    }

    [Fact]
    public async Task AFreeSession_FromANewerServer_SaysWhoIsInsideBeforeTheyTrain()
    {
        Guid ana = Guid.NewGuid();
        using ScriptedHandler handler = new(HttpStatusCode.OK, $$"""
            {"id":"{{Guid.NewGuid()}}","mode":"free","phase":"waiting","view":"free","wod":{"id":"{{Guid.NewGuid()}}","title":"Libre","scoring":"for_time","segments":1,"closesAt":"2026-12-03T21:00:00Z","machines":["row"]},
             "serverNow":"2026-12-03T18:01:00Z","startsAt":null,"currentHeat":1,"heatCount":1,"lanes":0,"participants":1,
             "athletes":[],"heats":[],"lastHeat":null,"ranking":[],"rankingHidden":false,"screens":[],
             "inside":[{"userId":"{{ana}}","name":"Ana","lane":0,"ready":false,"sex":null,"ageGroup":null}],"somethingNewer":true}
            """);
        using HttpClient http = new(handler);

        CloudLiveSnapshot snapshot = await new HttpCloudApi(http).LiveAsync(s_server, "a", Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.Empty(snapshot.Athletes);
        CloudLiveEntry inside = Assert.Single(snapshot.Inside);
        Assert.Equal((ana, "Ana"), (inside.UserId, inside.Name));
    }

    [Fact]
    public async Task NoNetwork_IsUnreachable()
    {
        using ScriptedHandler handler = new(new HttpRequestException("Sin red."));
        using HttpClient http = new(handler);

        CloudApiException exception = await Assert.ThrowsAsync<CloudApiException>(() => new HttpCloudApi(http).SignOutAsync(s_server, "a", CancellationToken.None));

        Assert.Equal(CloudFailure.Unreachable, exception.Failure);
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body = string.Empty;
        private readonly Exception? _failure;

        public ScriptedHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public ScriptedHandler(Exception failure) => _failure = failure;

        public HttpRequestMessage? Request { get; private set; }

        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return _failure is not null
                ? throw _failure
                : new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "application/json") };
        }
    }
}
