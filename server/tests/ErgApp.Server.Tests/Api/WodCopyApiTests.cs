using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Inbox;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;

namespace ErgApp.Server.Tests.Api;

public sealed class WodCopyApiTests
{
    private static readonly DateOnly s_thisMonday = MondayOf(DaytimeZone.Today);

    private static WodRequest Wod(DateOnly day, string title, string? kind = null) => new(day, title, "Ritmo de 2k", ResultScorings.ForTime, true, null,
        [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 2000, TargetStrokeRate: 26)], Kind: kind);

    [Fact]
    public async Task AWeekIsCopied_DayByDay_WithItsPlan_AndADayWithADailyWodKeepsIt()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        DateOnly nextMonday = s_thisMonday.AddDays(7);
        await CreateAsync(server, box, Wod(s_thisMonday, "Lunes 2k"));
        await CreateAsync(server, box, Wod(s_thisMonday.AddDays(2), "Miércoles 2k"));
        await CreateAsync(server, box, Wod(s_thisMonday.AddDays(2), "Extra técnica", WodKinds.Extra));
        await CreateAsync(server, box, Wod(nextMonday.AddDays(2), "Ya planificado"));

        HttpResponseMessage response = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods/copy-week", new CopyWeekRequest(s_thisMonday, nextMonday), ContractsJsonContext.Default.CopyWeekRequest);
        CopyWeekResponse copy = (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.CopyWeekResponse))!;
        IReadOnlyList<WodResponse> nextWeek = (await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods?from={nextMonday:yyyy-MM-dd}&to={nextMonday.AddDays(6):yyyy-MM-dd}", ContractsJsonContext.Default.IReadOnlyListWodResponse))!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, copy.Skipped);
        Assert.Equal(["Lunes 2k", "Extra técnica"], copy.Copied.Select(wod => wod.Title).Order(StringComparer.Ordinal).Reverse());
        WodResponse monday = nextWeek.Single(wod => wod.Title == "Lunes 2k");
        Assert.Equal((nextMonday, "Ritmo de 2k", 26), (monday.Day, monday.Description, Assert.Single(monday.Segments).TargetStrokeRate));
        Assert.Equal("Ya planificado", nextWeek.Single(wod => wod.Day == nextMonday.AddDays(2) && wod.Kind == WodKinds.Daily).Title);
    }

    [Fact]
    public async Task OnlyACoach_CopiesAWeek_FromMondayToMonday_AndAFarAwayWeekIsNotAnnounced()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        await CreateAsync(server, box, Wod(s_thisMonday.AddDays(-7), "Hace dos semanas"));
        int noticesBefore = (await NoticesAsync(server, box.Athlete)).Items.Count;

        HttpResponseMessage byAthlete = await Client(server, box.Athlete).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods/copy-week", new CopyWeekRequest(s_thisMonday, s_thisMonday.AddDays(7)), ContractsJsonContext.Default.CopyWeekRequest);
        HttpResponseMessage notMonday = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods/copy-week", new CopyWeekRequest(s_thisMonday.AddDays(1), s_thisMonday.AddDays(8)), ContractsJsonContext.Default.CopyWeekRequest);
        HttpResponseMessage farAway = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods/copy-week", new CopyWeekRequest(s_thisMonday.AddDays(-7), s_thisMonday.AddDays(21)), ContractsJsonContext.Default.CopyWeekRequest);
        NoticesPageResponse inbox = await NoticesAsync(server, box.Athlete);

        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
        Assert.Equal(ErrorCodes.InvalidWod, await ApiClient.CodeOfAsync(notMonday));
        Assert.Equal(HttpStatusCode.OK, farAway.StatusCode);
        Assert.Equal(noticesBefore, inbox.Items.Count);
    }

    [Fact]
    public async Task TheLibrary_HasTheLatestOfEachTitle_FoundByPartOfIt_ForCoaches()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        await CreateAsync(server, box, Wod(s_thisMonday.AddDays(-14), "2k test"));
        await CreateAsync(server, box, Wod(s_thisMonday.AddDays(-7), "2K Test"));
        await CreateAsync(server, box, Wod(s_thisMonday.AddDays(-6), "Escalera"));

        IReadOnlyList<WodResponse> all = (await Client(server, box.Coach).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods/library", ContractsJsonContext.Default.IReadOnlyListWodResponse))!;
        IReadOnlyList<WodResponse> found = (await Client(server, box.Coach).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods/library?search=esca", ContractsJsonContext.Default.IReadOnlyListWodResponse))!;
        HttpResponseMessage byAthlete = await Client(server, box.Athlete).GetAsync(new Uri($"/v1/boxes/{box.Id}/wods/library", UriKind.Relative));

        Assert.Equal(["Escalera", "2K Test"], all.Select(wod => wod.Title));
        Assert.Equal("Escalera", Assert.Single(found).Title);
        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
    }

    private static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private static async Task CreateAsync(ServerFactory server, Box box, WodRequest request)
        => (await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", request, ContractsJsonContext.Default.WodRequest)).EnsureSuccessStatusCode();

    private static async Task<NoticesPageResponse> NoticesAsync(ServerFactory server, string token)
        => (await Client(server, token).GetFromJsonAsync("/v1/me/notices", ContractsJsonContext.Default.NoticesPageResponse))!;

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
