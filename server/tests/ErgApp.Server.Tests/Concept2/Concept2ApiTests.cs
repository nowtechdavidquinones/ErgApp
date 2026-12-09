using System.Globalization;
using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Concept2;
using ErgApp.Contracts.V1.Results;
using ErgApp.Server.Application.Concept2;
using ErgApp.Server.Domain.Concept2;
using ErgApp.Server.Tests.Api;

using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Server.Tests.Concept2;

public sealed class Concept2ApiTests
{
    private static readonly Dictionary<string, string?> s_on = new()
    {
        ["Concept2:ClientId"] = "splitbox-test",
        ["Concept2:ClientSecret"] = "not-a-real-secret",
        ["Concept2:PollInterval"] = "01:00:00",
    };

    [Fact]
    public async Task WithoutTheAppsKeys_TheLogbookIsOff_AndNothingIsOffered()
    {
        using ServerFactory server = new();
        string athlete = await AthleteAsync(server);

        Concept2StatusResponse status = await StatusAsync(server, athlete);
        HttpResponseMessage connect = await Client(server, athlete).PostAsJsonAsync("/v1/me/concept2/connect", new Concept2ConnectRequest("Europe/Madrid"), ContractsJsonContext.Default.Concept2ConnectRequest);

        Assert.False(status.Available);
        Assert.Equal(ErrorCodes.Concept2Unavailable, await ApiClient.CodeOfAsync(connect));
    }

    [Fact]
    public async Task Connecting_SendsTheAthleteToTheLogbook_AndTheStateBringsThemBackOnce()
    {
        using ServerFactory server = new(s_on);
        string athlete = await AthleteAsync(server);

        Uri authorize = await ConnectAsync(server, athlete);
        string state = StateOf(authorize);
        HttpResponseMessage back = await server.CreateClient().GetAsync(new Uri($"/v1/concept2/callback?code=good&state={state}", UriKind.Relative));
        HttpResponseMessage again = await server.CreateClient().GetAsync(new Uri($"/v1/concept2/callback?code=good&state={state}", UriKind.Relative));
        HttpResponseMessage badZone = await Client(server, athlete).PostAsJsonAsync("/v1/me/concept2/connect", new Concept2ConnectRequest("Mars/Olympus"), ContractsJsonContext.Default.Concept2ConnectRequest);
        Concept2StatusResponse status = await StatusAsync(server, athlete);

        Assert.StartsWith("https://log-dev.concept2.com/oauth/authorize?client_id=splitbox-test&scope=user%3Aread%2Cresults%3Awrite&response_type=code&redirect_uri=", authorize.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, back.StatusCode);
        Assert.Contains("ana_rows", await back.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Equal(ErrorCodes.InvalidTimeZone, await ApiClient.CodeOfAsync(badZone));
        Assert.Equal((true, true, "ana_rows", true, false), (status.Available, status.Connected, status.Username, status.UploadsAutomatically, status.NeedsReconnect));
    }

    [Fact]
    public async Task OnlyWorkoutsMeasuredOnOnePm5_GoUp_AsTheLogbookWantsThem_AndNeverTwice()
    {
        using ServerFactory server = new(s_on);
        string athlete = await AthleteAsync(server);
        DateTimeOffset start = DateTimeOffset.UtcNow.AddMinutes(-40);
        Guid before = await UploadAsync(server, athlete, Intervals(start.AddHours(-3)));
        await LinkAsync(server, athlete);

        Guid intervals = await UploadAsync(server, athlete, Intervals(start));
        await UploadAsync(server, athlete, Mixed(start.AddMinutes(10)));
        await RunAsync(server);
        await RunAsync(server);
        HttpResponseMessage sendOld = await Client(server, athlete).PostAsync(new Uri($"/v1/me/concept2/results/{before}", UriKind.Relative), null);
        HttpResponseMessage sendTwice = await Client(server, athlete).PostAsync(new Uri($"/v1/me/concept2/results/{intervals}", UriKind.Relative), null);
        await RunAsync(server);
        Concept2StatusResponse status = await StatusAsync(server, athlete);

        Assert.Equal(2, server.Logbook.Added.Count);
        Concept2Workout sent = server.Logbook.Added.First().Workout;
        DateTimeOffset ended = start.AddSeconds(100 + 60 + 100);
        Assert.Equal(("rower", "FixedDistanceInterval", 1000, 2000, 600, "H"), (sent.Type, sent.WorkoutType, sent.Distance, sent.Time, sent.RestTime, sent.WeightClass));
        Assert.Equal(TimeZoneInfo.ConvertTime(ended, TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid")).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), sent.Date);
        Assert.Equal([600, 0], sent.Intervals.Select(interval => interval.RestTime));
        Assert.Equal(HttpStatusCode.OK, sendOld.StatusCode);
        Assert.Equal(Concept2UploadStates.Uploaded, (await sendTwice.Content.ReadFromJsonAsync(ContractsJsonContext.Default.Concept2UploadResponse))!.State);
        Assert.Equal((2, 0, 0), (status.Uploaded, status.Pending, status.NotUploaded));
    }

    [Fact]
    public async Task AWorkoutThatDoesNotGoUp_OrSomeoneElses_IsSaidSo()
    {
        using ServerFactory server = new(s_on);
        string athlete = await AthleteAsync(server);
        string other = await AthleteAsync(server, "otro@box.com");
        await LinkAsync(server, athlete);
        Guid mixed = await UploadAsync(server, athlete, Mixed(DateTimeOffset.UtcNow.AddMinutes(-30)));
        Guid theirs = await UploadAsync(server, other, Intervals(DateTimeOffset.UtcNow.AddMinutes(-30)));

        HttpResponseMessage notEligible = await Client(server, athlete).PostAsync(new Uri($"/v1/me/concept2/results/{mixed}", UriKind.Relative), null);
        HttpResponseMessage notMine = await Client(server, athlete).PostAsync(new Uri($"/v1/me/concept2/results/{theirs}", UriKind.Relative), null);
        HttpResponseMessage notLinked = await Client(server, other).PostAsync(new Uri($"/v1/me/concept2/results/{theirs}", UriKind.Relative), null);

        Assert.Equal(ErrorCodes.Concept2NotEligible, await ApiClient.CodeOfAsync(notEligible));
        Assert.Equal(HttpStatusCode.NotFound, notMine.StatusCode);
        Assert.Equal(ErrorCodes.Concept2NotLinked, await ApiClient.CodeOfAsync(notLinked));
    }

    [Fact]
    public async Task AnEndingToken_IsRenewed_AndARefusedOne_AsksToConnectAgain_WithoutLosingTheWorkout()
    {
        using ServerFactory server = new(s_on);
        string athlete = await AthleteAsync(server);
        server.Logbook.Lifetime = TimeSpan.FromMinutes(2);
        await LinkAsync(server, athlete);
        await UploadAsync(server, athlete, Intervals(DateTimeOffset.UtcNow.AddMinutes(-30)));

        await RunAsync(server);
        server.Logbook.RefreshWorks = false;
        await UploadAsync(server, athlete, Intervals(DateTimeOffset.UtcNow.AddMinutes(-20)));
        await RunAsync(server);
        Concept2StatusResponse broken = await StatusAsync(server, athlete);

        Assert.Equal("access-2", Assert.Single(server.Logbook.Added).Token);
        Assert.True(broken.NeedsReconnect);
        Assert.Equal((1, 1), (broken.Uploaded, broken.Pending));
    }

    [Fact]
    public async Task Disconnecting_ForgetsTheTokens_AndWhatWasWaiting()
    {
        using ServerFactory server = new(s_on);
        string athlete = await AthleteAsync(server);
        await LinkAsync(server, athlete);
        await UploadAsync(server, athlete, Intervals(DateTimeOffset.UtcNow.AddMinutes(-30)));
        HttpResponseMessage manual = await Client(server, athlete).PutAsJsonAsync("/v1/me/concept2", new Concept2SettingsRequest(false), ContractsJsonContext.Default.Concept2SettingsRequest);

        HttpResponseMessage gone = await Client(server, athlete).DeleteAsync(new Uri("/v1/me/concept2", UriKind.Relative));
        await RunAsync(server);
        Concept2StatusResponse status = await StatusAsync(server, athlete);

        Assert.False((await manual.Content.ReadFromJsonAsync(ContractsJsonContext.Default.Concept2StatusResponse))!.UploadsAutomatically);
        Assert.Equal(HttpStatusCode.NoContent, gone.StatusCode);
        Assert.False(status.Connected);
        Assert.Empty(server.Logbook.Added);
    }

    private static UploadResultRequest Intervals(DateTimeOffset start) => new(Guid.NewGuid(), null, "2×500", ResultOrigins.Monitor, ResultScorings.Intervals, false, 2, false, start,
    [
        new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, start, 100_000, 500, 30, 28, 250, AverageHeartRate: 150, StrokeCount: 47, DragFactor: 120),
        new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, start.AddSeconds(160), 100_000, 500, 30, 28, 250, AverageHeartRate: 160, StrokeCount: 47, DragFactor: 120),
    ]);

    private static UploadResultRequest Mixed(DateTimeOffset start) => new(Guid.NewGuid(), null, "Correr y remar", ResultOrigins.Monitor, ResultScorings.ForTime, true, 2, false, start,
    [
        new ResultSegmentDto(null, "Correr", ResultTargets.Meters, 400, start, 100_000, 0, 0, 0, 0, Movement: "run"),
        new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, start.AddSeconds(100), 100_000, 500, 30, 28, 250),
    ]);

    private static async Task<string> AthleteAsync(ServerFactory server, string email = "admin@box.com")
        => (await server.BoxWithAdminAsync($"Box de {email}", email)).Admin.AccessToken;

    private static async Task<Uri> ConnectAsync(ServerFactory server, string token)
    {
        HttpResponseMessage response = await Client(server, token).PostAsJsonAsync("/v1/me/concept2/connect", new Concept2ConnectRequest("Europe/Madrid"), ContractsJsonContext.Default.Concept2ConnectRequest);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.Concept2ConnectResponse))!.AuthorizeUrl;
    }

    private static async Task LinkAsync(ServerFactory server, string token)
    {
        string state = StateOf(await ConnectAsync(server, token));
        (await server.CreateClient().GetAsync(new Uri($"/v1/concept2/callback?code=good&state={state}", UriKind.Relative))).EnsureSuccessStatusCode();
    }

    private static string StateOf(Uri authorize) => authorize.Query.Split('&').Single(part => part.StartsWith("state=", StringComparison.Ordinal))["state=".Length..];

    private static async Task<Guid> UploadAsync(ServerFactory server, string token, UploadResultRequest result)
    {
        (await Client(server, token).PostAsJsonAsync("/v1/results", result, ContractsJsonContext.Default.UploadResultRequest)).EnsureSuccessStatusCode();
        return result.Id;
    }

    private static Task<bool> RunAsync(ServerFactory server)
        => server.WithScopeAsync(async services =>
        {
            await services.GetRequiredService<Concept2Uploads>().RunOnceAsync(CancellationToken.None);
            return true;
        });

    private static async Task<Concept2StatusResponse> StatusAsync(ServerFactory server, string token)
        => (await Client(server, token).GetFromJsonAsync("/v1/me/concept2", ContractsJsonContext.Default.Concept2StatusResponse))!;

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);
}
