using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Results;

namespace ErgApp.Server.Tests.Api;

public sealed class ResultApiTests
{
    private static readonly DateTimeOffset s_start = DateTimeOffset.UtcNow.AddHours(-2);

    [Fact]
    public async Task AnUploadedResult_IsScoredByTheServer_AndSendingItAgainDoesNotDuplicateIt()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        UploadResultRequest result = ThreeMachines(Guid.NewGuid(), box.Id);

        HttpResponseMessage first = await Upload(server, box.Athlete, result);
        HttpResponseMessage again = await Upload(server, box.Athlete, result);
        HttpResponseMessage stolen = await Upload(server, box.Coach, result);
        ResultResponse saved = (await first.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ResultResponse))!;

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Conflict), (first.StatusCode, again.StatusCode, stolen.StatusCode));
        Assert.Equal(ErrorCodes.ResultIdTaken, await ApiClient.CodeOfAsync(stolen));
        Assert.Equal((415_000, 2_000, true, ResultReviews.NotNeeded, 3), (saved.Summary.TotalTimeMs, saved.Summary.TotalMeters, saved.Summary.IsFinished, saved.Summary.Review, saved.Segments.Count));
        Assert.Single((await MyResults(server, box.Athlete)).Items);
    }

    [Fact]
    public async Task HowTheStrokesWent_IsKeptWithTheSegment_AndALineThatIsNotOneIsLeftOut()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string technique = StrokeTechniques.Encode(new StrokeTechniqueValues(90, 1050, 410, 700, 780, 700, 1300, 520, [.. Enumerable.Range(0, StrokeTechniques.CurvePoints).Select(index => index * 30)]));
        UploadResultRequest result = ThreeMachines(Guid.NewGuid(), null);
        UploadResultRequest withTechnique = result with { Segments = [result.Segments[0] with { Technique = technique }, result.Segments[1] with { Technique = "1|not|a|technique" }, result.Segments[2]] };

        ResultResponse saved = (await (await Upload(server, box.Athlete, withTechnique)).Content.ReadFromJsonAsync(ContractsJsonContext.Default.ResultResponse))!;
        ResultsDetailPageResponse history = (await Client(server, box.Athlete).GetFromJsonAsync("/v1/me/results/full", ContractsJsonContext.Default.ResultsDetailPageResponse))!;

        Assert.Equal([technique, null, null], saved.Segments.Select(segment => segment.Technique));
        Assert.Equal(technique, history.Items.Single().Segments[0].Technique);
    }

    [Fact]
    public async Task AResultFromAnOlderApp_WithoutTheFieldsAddedSince_IsTakenAsBefore()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string at = s_start.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        string json = "{\"id\":\"" + Guid.NewGuid() + "\",\"boxId\":null,\"name\":\"500 m\",\"origin\":\"monitor\",\"scoring\":\"for_time\",\"transitionsIncluded\":true,\"plannedSegments\":1,\"isInterrupted\":false,\"startedAt\":\"" + at + "\"," +
            "\"segments\":[{\"machine\":\"row\",\"activity\":null,\"target\":\"meters\",\"targetValue\":500,\"startedAt\":\"" + at + "\",\"elapsedMs\":100000,\"meters\":500,\"calories\":30,\"averageStrokeRate\":28,\"averageWatts\":280}]}";
        using StringContent content = new(json, System.Text.Encoding.UTF8, "application/json");

        HttpResponseMessage response = await Client(server, box.Athlete).PostAsync(new Uri("/v1/results", UriKind.Relative), content);
        ResultResponse saved = (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ResultResponse))!;

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null(saved.Segments.Single().Technique);
    }

    [Fact]
    public async Task AnImpossibleResult_IsRefusedWithItsReasons()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        UploadResultRequest result = ThreeMachines(Guid.NewGuid(), null);
        UploadResultRequest tooFast = result with { Segments = [result.Segments[0], result.Segments[1] with { ElapsedMs = 50_000 }, result.Segments[2]] };
        UploadResultRequest unknownMachine = result with { Segments = [result.Segments[0] with { Machine = "treadmill" }, result.Segments[1], result.Segments[2]] };

        HttpResponseMessage fast = await Upload(server, box.Athlete, tooFast);
        HttpResponseMessage machine = await Upload(server, box.Athlete, unknownMachine);

        Assert.Equal(ErrorCodes.InvalidResult, await ApiClient.CodeOfAsync(fast));
        Assert.Contains("impossible_pace", await Details(fast));
        Assert.Contains("machine", await Details(machine));
    }

    [Fact]
    public async Task AResultSharedWithTheBox_IsSeenByItsMembers_ButOnlyItsOwnerChangesIt()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        (Guid otherBox, TokensResponse stranger) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");
        UploadResultRequest result = ThreeMachines(Guid.NewGuid(), box.Id);
        await Upload(server, box.Athlete, result);

        ResultsPageResponse seenByCoach = (await Client(server, box.Coach).GetFromJsonAsync($"/v1/boxes/{box.Id}/results", ContractsJsonContext.Default.ResultsPageResponse))!;
        HttpResponseMessage detailByCoach = await Client(server, box.Coach).GetAsync(new Uri($"/v1/results/{result.Id}", UriKind.Relative));
        HttpResponseMessage detailByStranger = await Client(server, stranger.AccessToken).GetAsync(new Uri($"/v1/results/{result.Id}", UriKind.Relative));
        HttpResponseMessage deleteByCoach = await Client(server, box.Coach).DeleteAsync(new Uri($"/v1/results/{result.Id}", UriKind.Relative));
        HttpResponseMessage toOtherBox = await Client(server, box.Athlete).PutAsJsonAsync($"/v1/results/{result.Id}/box", new ShareResultRequest(otherBox), ContractsJsonContext.Default.ShareResultRequest);
        HttpResponseMessage unshare = await Client(server, box.Athlete).PutAsJsonAsync($"/v1/results/{result.Id}/box", new ShareResultRequest(null), ContractsJsonContext.Default.ShareResultRequest);
        ResultsPageResponse afterUnsharing = (await Client(server, box.Coach).GetFromJsonAsync($"/v1/boxes/{box.Id}/results", ContractsJsonContext.Default.ResultsPageResponse))!;
        HttpResponseMessage delete = await Client(server, box.Athlete).DeleteAsync(new Uri($"/v1/results/{result.Id}", UriKind.Relative));

        Assert.Equal("Ana", Assert.Single(seenByCoach.Items).DisplayName);
        Assert.Equal(HttpStatusCode.OK, detailByCoach.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, detailByStranger.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deleteByCoach.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, toOtherBox.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, unshare.StatusCode);
        Assert.Empty(afterUnsharing.Items);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Empty((await MyResults(server, box.Athlete)).Items);
    }

    [Fact]
    public async Task MyResults_ComeNewestFirst_InPages()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        for (int day = 3; day >= 1; day--)
        {
            UploadResultRequest result = ThreeMachines(Guid.NewGuid(), null, s_start.AddDays(-day));
            (await Upload(server, box.Athlete, result)).EnsureSuccessStatusCode();
        }

        ResultsPageResponse first = await MyResults(server, box.Athlete, "?take=2");
        ResultsPageResponse second = await MyResults(server, box.Athlete, $"?take=2&before={Uri.EscapeDataString(first.Next!.Value.ToString("O"))}");

        Assert.Equal(2, first.Items.Count);
        Assert.True(first.Items[0].StartedAt > first.Items[1].StartedAt);
        Assert.True(second.Items.Single().StartedAt < first.Items[1].StartedAt);
        Assert.Null(second.Next);
    }

    [Fact]
    public async Task AResultTypedInByHand_WaitsForACoach_WhoIsNeverItsOwner()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        UploadResultRequest athletes = ThreeMachines(Guid.NewGuid(), box.Id) with { Origin = ResultOrigins.Manual };
        UploadResultRequest coachs = ThreeMachines(Guid.NewGuid(), box.Id) with { Origin = ResultOrigins.Manual };
        await Upload(server, box.Athlete, athletes);
        await Upload(server, box.Coach, coachs);

        ResultsPageResponse pending = (await Client(server, box.Coach).GetFromJsonAsync($"/v1/boxes/{box.Id}/results?pending=true", ContractsJsonContext.Default.ResultsPageResponse))!;
        HttpResponseMessage byAthlete = await Review(server, box.Athlete, box.Id, athletes.Id);
        HttpResponseMessage ownByCoach = await Review(server, box.Coach, box.Id, coachs.Id);
        HttpResponseMessage approved = await Review(server, box.Coach, box.Id, athletes.Id);
        HttpResponseMessage twice = await Review(server, box.Coach, box.Id, athletes.Id);
        ResultResponse detail = (await Client(server, box.Athlete).GetFromJsonAsync($"/v1/results/{athletes.Id}", ContractsJsonContext.Default.ResultResponse))!;

        Assert.Equal(2, pending.Items.Count);
        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, ownByCoach.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(ErrorCodes.NotPending, await ApiClient.CodeOfAsync(twice));
        Assert.Equal((ResultReviews.Approved, "Foto clara"), (detail.Summary.Review, detail.ReviewNote));
    }

    [Fact]
    public async Task OnceTheCoachDecides_ThePhotoLeavesTheServer_AndNoNewOneIsTaken()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        UploadResultRequest result = ThreeMachines(Guid.NewGuid(), box.Id) with { Origin = ResultOrigins.Manual };
        await Upload(server, box.Athlete, result);
        (await Photo(server, box.Athlete, result.Id, JpegWithExif(), "image/jpeg")).EnsureSuccessStatusCode();

        HttpResponseMessage approved = await Review(server, box.Coach, box.Id, result.Id);
        HttpResponseMessage photoAfter = await Client(server, box.Coach).GetAsync(new Uri($"/v1/results/{result.Id}/photo", UriKind.Relative));
        HttpResponseMessage another = await Photo(server, box.Athlete, result.Id, JpegWithExif(), "image/jpeg");
        ResultResponse detail = (await Client(server, box.Athlete).GetFromJsonAsync($"/v1/results/{result.Id}", ContractsJsonContext.Default.ResultResponse))!;

        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, photoAfter.StatusCode);
        Assert.Equal(ErrorCodes.NotPending, await ApiClient.CodeOfAsync(another));
        Assert.False(detail.Summary.HasPhoto);
    }

    [Fact]
    public async Task ThePhoto_LosesItsMetadata_AndOnlyItsOwnerAndTheCoachesSeeIt()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        CreatedMemberResponse pau = await server.AddMemberAsync(box.Id, box.Manager, "pau@box.com");
        string other = (await server.FirstSignInAsync("pau@box.com", pau.TemporaryPassword!)).AccessToken;
        UploadResultRequest result = ThreeMachines(Guid.NewGuid(), box.Id) with { Origin = ResultOrigins.Manual };
        await Upload(server, box.Athlete, result);
        byte[] withExif = JpegWithExif();

        HttpResponseMessage garbage = await Photo(server, box.Athlete, result.Id, [1, 2, 3, 4, 5], "image/jpeg");
        HttpResponseMessage huge = await Photo(server, box.Athlete, result.Id, new byte[3 * 1024 * 1024], "image/jpeg");
        HttpResponseMessage saved = await Photo(server, box.Athlete, result.Id, withExif, "image/jpeg");
        HttpResponseMessage byOtherMember = await Client(server, other).GetAsync(new Uri($"/v1/results/{result.Id}/photo", UriKind.Relative));
        HttpResponseMessage byCoach = await Client(server, box.Coach).GetAsync(new Uri($"/v1/results/{result.Id}/photo", UriKind.Relative));
        byte[] stored = await byCoach.Content.ReadAsByteArrayAsync();

        Assert.Equal(ErrorCodes.InvalidPhoto, await ApiClient.CodeOfAsync(garbage));
        Assert.Equal(HttpStatusCode.BadRequest, huge.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byOtherMember.StatusCode);
        Assert.Equal("image/jpeg", byCoach.Content.Headers.ContentType!.MediaType);
        Assert.Equal(withExif.Length - ExifSegmentLength, stored.Length);
        Assert.DoesNotContain("Exif", System.Text.Encoding.ASCII.GetString(stored), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithATemporaryPassword_NothingCanBeUploaded()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        CreatedMemberResponse pau = await server.AddMemberAsync(box.Id, box.Manager, "pau@box.com");
        TokensResponse firstTime = await server.CreateClient().SignInAsync("pau@box.com", pau.TemporaryPassword!, server);

        HttpResponseMessage response = await Upload(server, firstTime.AccessToken, ThreeMachines(Guid.NewGuid(), null));

        Assert.Equal(ErrorCodes.MustChangePassword, await ApiClient.CodeOfAsync(response));
    }

    private const int ExifSegmentLength = 2 + 2 + 14;

    /// <summary>A tiny JPEG skeleton with an EXIF segment: enough for the cleaner, which never decodes the picture.</summary>
    private static byte[] JpegWithExif()
    {
        List<byte> jpeg = [0xFF, 0xD8];
        jpeg.AddRange([0xFF, 0xE0, 0x00, 0x10, .. "JFIF"u8.ToArray(), 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00]);
        jpeg.AddRange([0xFF, 0xE1, 0x00, 0x10, .. "Exif"u8.ToArray(), 0x00, 0x00, .. "GPS-DATA"u8.ToArray()]);
        jpeg.AddRange([0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x02, 0xD0, 0x05, 0x00, 0x01, 0x01, 0x11, 0x00]);
        jpeg.AddRange([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00, 0x12, 0x34, 0x56, 0xFF, 0xD9]);
        return [.. jpeg];
    }

    private static UploadResultRequest ThreeMachines(Guid id, Guid? boxId, DateTimeOffset? start = null)
    {
        DateTimeOffset at = start ?? s_start;
        return new UploadResultRequest(id, boxId, "Tres máquinas", ResultOrigins.Monitor, ResultScorings.ForTime, true, 3, false, at,
        [
            new ResultSegmentDto(ResultMachines.Ski, null, ResultTargets.Meters, 500, at, 135_000, 500, 30, 40, 200, StrokeCount: 90, DragFactor: 100),
            new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, at.AddSeconds(155), 125_000, 500, 32, 26, 220),
            new ResultSegmentDto(ResultMachines.Bike, null, ResultTargets.Meters, 1000, at.AddSeconds(300), 115_000, 1000, 25, 85, 210),
        ]);
    }

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);

    private static Task<HttpResponseMessage> Upload(ServerFactory server, string token, UploadResultRequest result)
        => Client(server, token).PostAsJsonAsync("/v1/results", result, ContractsJsonContext.Default.UploadResultRequest);

    private static Task<HttpResponseMessage> Review(ServerFactory server, string token, Guid boxId, Guid resultId)
        => Client(server, token).PostAsJsonAsync($"/v1/boxes/{boxId}/results/{resultId}/review", new ReviewResultRequest(true, "Foto clara"), ContractsJsonContext.Default.ReviewResultRequest);

    private static async Task<HttpResponseMessage> Photo(ServerFactory server, string token, Guid resultId, byte[] bytes, string type)
    {
        using ByteArrayContent content = new(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(type);
        return await Client(server, token).PutAsync(new Uri($"/v1/results/{resultId}/photo", UriKind.Relative), content);
    }

    private static async Task<ResultsPageResponse> MyResults(ServerFactory server, string token, string query = "")
        => (await Client(server, token).GetFromJsonAsync($"/v1/me/results{query}", ContractsJsonContext.Default.ResultsPageResponse))!;

    private static async Task<string> Details(HttpResponseMessage response) => await response.Content.ReadAsStringAsync();

    /// <summary>A box with its manager, a coach and an athlete called Ana, all past their temporary passwords.</summary>
    private sealed record Box(Guid Id, string Manager, string Coach, string Athlete)
    {
        public static async Task<Box> CreateAsync(ServerFactory server)
        {
            (Guid boxId, TokensResponse manager) = await server.BoxWithAdminAsync("Box Splitbox", "admin@box.com");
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
