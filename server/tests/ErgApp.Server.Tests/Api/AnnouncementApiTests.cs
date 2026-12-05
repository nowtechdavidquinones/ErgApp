using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Announcements;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Inbox;

namespace ErgApp.Server.Tests.Api;

public sealed class AnnouncementApiTests
{
    private static AnnouncementRequest ForAWeek(string title = "Sábado: open box")
        => new(title, "De 10:00 a 13:00, trae a un amigo.", DateTimeOffset.UtcNow.AddDays(7));

    [Fact]
    public async Task OnlyACoach_PutsOneUp_AndEveryoneElseInTheBox_IsToldAndSeesIt()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);

        HttpResponseMessage byAthlete = await Client(server, box.Athlete).PostAsJsonAsync($"/v1/boxes/{box.Id}/announcements", ForAWeek(), ContractsJsonContext.Default.AnnouncementRequest);
        HttpResponseMessage posted = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/announcements", ForAWeek(), ContractsJsonContext.Default.AnnouncementRequest);
        IReadOnlyList<AnnouncementResponse> seen = await ListAsync(server, box.Athlete, box.Id);
        NoticesPageResponse anasInbox = await NoticesAsync(server, box.Athlete);
        NoticesPageResponse coachsInbox = await NoticesAsync(server, box.Coach);

        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
        Assert.Equal(HttpStatusCode.Created, posted.StatusCode);
        AnnouncementResponse only = Assert.Single(seen);
        Assert.Equal(("Sábado: open box", true), (only.Title, only.IsShown));
        NoticeResponse notice = Assert.Single(anasInbox.Items);
        Assert.Equal((NoticeKinds.Announcement, "Sábado: open box", only.Id), (notice.Kind, notice.Title, notice.SubjectId));
        Assert.DoesNotContain(coachsInbox.Items, item => item.Kind == NoticeKinds.Announcement);
    }

    [Fact]
    public async Task AnExpiredOne_LeavesTheAthletesList_ButTheCoachStillSeesIt()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        HttpClient coach = Client(server, box.Coach);
        AnnouncementResponse posted = await PostAsync(server, box, ForAWeek());

        HttpResponseMessage ended = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/announcements/{posted.Id}", ForAWeek() with { ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(2) }, ContractsJsonContext.Default.AnnouncementRequest);
        await Task.Delay(TimeSpan.FromSeconds(3));
        IReadOnlyList<AnnouncementResponse> athletes = await ListAsync(server, box.Athlete, box.Id);
        IReadOnlyList<AnnouncementResponse> coachs = (await coach.GetFromJsonAsync($"/v1/boxes/{box.Id}/announcements?all=true", ContractsJsonContext.Default.IReadOnlyListAnnouncementResponse))!;
        HttpResponseMessage allByAthlete = await Client(server, box.Athlete).GetAsync(new Uri($"/v1/boxes/{box.Id}/announcements?all=true", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        Assert.Empty(athletes);
        Assert.False(Assert.Single(coachs).IsShown);
        Assert.Equal(HttpStatusCode.Forbidden, allByAthlete.StatusCode);
    }

    [Fact]
    public async Task ItNeedsATitle_AndAnEndWithinSixtyDays_AndACoachCanTakeItDown()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        HttpClient coach = Client(server, box.Coach);

        HttpResponseMessage untitled = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/announcements", ForAWeek("  "), ContractsJsonContext.Default.AnnouncementRequest);
        HttpResponseMessage past = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/announcements", ForAWeek() with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1) }, ContractsJsonContext.Default.AnnouncementRequest);
        HttpResponseMessage tooFar = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/announcements", ForAWeek() with { ExpiresAt = DateTimeOffset.UtcNow.AddDays(61) }, ContractsJsonContext.Default.AnnouncementRequest);
        AnnouncementResponse posted = await PostAsync(server, box, ForAWeek());
        HttpResponseMessage removedByAthlete = await Client(server, box.Athlete).DeleteAsync(new Uri($"/v1/boxes/{box.Id}/announcements/{posted.Id}", UriKind.Relative));
        HttpResponseMessage removed = await coach.DeleteAsync(new Uri($"/v1/boxes/{box.Id}/announcements/{posted.Id}", UriKind.Relative));

        Assert.Equal(ErrorCodes.InvalidAnnouncement, await ApiClient.CodeOfAsync(untitled));
        Assert.Equal(ErrorCodes.InvalidAnnouncement, await ApiClient.CodeOfAsync(past));
        Assert.Equal(ErrorCodes.InvalidAnnouncement, await ApiClient.CodeOfAsync(tooFar));
        Assert.Equal(HttpStatusCode.Forbidden, removedByAthlete.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Empty(await ListAsync(server, box.Athlete, box.Id));
    }

    [Fact]
    public async Task SomeoneFromAnotherBox_CannotReadThem()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        await PostAsync(server, box, ForAWeek());
        (Guid _, TokensResponse stranger) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");

        HttpResponseMessage read = await Client(server, stranger.AccessToken).GetAsync(new Uri($"/v1/boxes/{box.Id}/announcements", UriKind.Relative));

        // As for anything of a box one is not in: it does not even exist for them.
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
    }

    private static async Task<AnnouncementResponse> PostAsync(ServerFactory server, Box box, AnnouncementRequest request)
    {
        HttpResponseMessage response = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/announcements", request, ContractsJsonContext.Default.AnnouncementRequest);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.AnnouncementResponse))!;
    }

    private static async Task<IReadOnlyList<AnnouncementResponse>> ListAsync(ServerFactory server, string token, Guid boxId)
        => (await Client(server, token).GetFromJsonAsync($"/v1/boxes/{boxId}/announcements", ContractsJsonContext.Default.IReadOnlyListAnnouncementResponse))!;

    private static async Task<NoticesPageResponse> NoticesAsync(ServerFactory server, string token)
        => (await Client(server, token).GetFromJsonAsync("/v1/me/notices", ContractsJsonContext.Default.NoticesPageResponse))!;

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);

    /// <summary>A box with its manager, a coach and an athlete, past their temporary passwords.</summary>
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
