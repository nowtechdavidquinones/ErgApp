using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Plans;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;

namespace ErgApp.Server.Tests.Api;

public sealed class PlanApiTests
{
    private static readonly DateOnly s_today = DaytimeZone.Today;
    private static readonly DateOnly s_thisMonday = s_today.AddDays(-(((int)s_today.DayOfWeek + 6) % 7));
    private static readonly int s_todayNumber = ((int)s_today.DayOfWeek + 6) % 7 + 1;

    private static PlanSessionDto Session(int week, int day, string title, int meters = 2000) => new(week, day, title, "Ritmo cómodo", ResultScorings.ForTime, true, null,
        [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, meters, TargetStrokeRate: 22, RestAfterMs: 60_000)]);

    private static PlanRequest Plan(string name = "Base aeróbica", int weeks = 4) => new(name, "Cuatro semanas de base", weeks,
        [Session(1, s_todayNumber, "Semana 1 hoy"), Session(2, s_todayNumber, "Semana 2 hoy", 3000), Session(1, s_todayNumber, "Segunda sesión", 1000), Session(4, 7, "Último domingo")]);

    [Fact]
    public async Task ACoach_WritesAPlan_AndAnAthleteWhoJoins_GetsTodaysSessions_OfTheWeekTheyAreIn()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        PlanResponse created = await CreateAsync(server, box, Plan());

        PlanResponse joinedLastWeek = await JoinAsync(server, box.Athlete, created.Id, s_thisMonday.AddDays(-7));
        IReadOnlyList<PlanTodayResponse> today = await TodayAsync(server, box);
        IReadOnlyList<PlanSummaryResponse> list = (await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/plans", ContractsJsonContext.Default.IReadOnlyListPlanSummaryResponse))!;

        Assert.Equal((4, 4), (created.Weeks, created.Sessions.Count));
        Assert.Equal((s_thisMonday.AddDays(-7), 2), (joinedLastWeek.MyStart, joinedLastWeek.MyWeek));
        Assert.Null(joinedLastWeek.Roster);
        PlanTodayResponse plan = Assert.Single(today);
        Assert.Equal((2, s_todayNumber), (plan.Week, plan.DayOfWeek));
        PlanSessionDto session = Assert.Single(plan.Sessions);
        Assert.Equal(("Semana 2 hoy", 3000, 60_000), (session.Title, Assert.Single(session.Segments).TargetValue, session.Segments[0].RestAfterMs));
        PlanSummaryResponse summary = Assert.Single(list);
        Assert.Equal((1, 4, 2), (summary.Athletes, summary.Sessions, summary.MyWeek));

        await JoinAsync(server, box.Athlete, created.Id, s_thisMonday);
        Assert.Equal(["Semana 1 hoy", "Segunda sesión"], Assert.Single(await TodayAsync(server, box)).Sessions.Select(day => day.Title));
    }

    [Fact]
    public async Task APlanNotStartedYet_IsListedWithoutAWeek_AndOneFinishedIsNotListedForToday()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        PlanResponse ahead = await CreateAsync(server, box, Plan("Empieza el lunes"));
        PlanResponse over = await CreateAsync(server, box, new PlanRequest("Ya terminado", null, 1, [Session(1, s_todayNumber, "Hoy")]));

        await JoinAsync(server, box.Athlete, ahead.Id, s_thisMonday.AddDays(7));
        await JoinAsync(server, box.Athlete, over.Id, s_thisMonday.AddDays(-14));
        PlanTodayResponse today = Assert.Single(await TodayAsync(server, box));

        Assert.Equal(("Empieza el lunes", null), (today.PlanName, today.Week));
        Assert.Empty(today.Sessions);
    }

    [Fact]
    public async Task OnlyACoach_WritesPlans_AndSeesWhoFollowsThem_AndABadPlanOrStartIsRefused()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        PlanResponse created = await CreateAsync(server, box, Plan());
        await JoinAsync(server, box.Athlete, created.Id, s_thisMonday);

        HttpResponseMessage byAthlete = await Client(server, box.Athlete).PostAsJsonAsync($"/v1/boxes/{box.Id}/plans", Plan(), ContractsJsonContext.Default.PlanRequest);
        HttpResponseMessage tooLong = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/plans", Plan(weeks: 13), ContractsJsonContext.Default.PlanRequest);
        HttpResponseMessage pastItsWeeks = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/plans", Plan(weeks: 2), ContractsJsonContext.Default.PlanRequest);
        HttpResponseMessage emptySession = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/plans",
            new PlanRequest("Vacío", null, 2, [new PlanSessionDto(1, 1, "Nada", null, ResultScorings.ForTime, true, null, [])]), ContractsJsonContext.Default.PlanRequest);
        HttpResponseMessage notAMonday = await Client(server, box.Athlete).PutAsJsonAsync($"/v1/me/plans/{created.Id}", new PlanEnrollmentRequest(s_thisMonday.AddDays(1)), ContractsJsonContext.Default.PlanEnrollmentRequest);
        HttpResponseMessage tooFar = await Client(server, box.Athlete).PutAsJsonAsync($"/v1/me/plans/{created.Id}", new PlanEnrollmentRequest(s_thisMonday.AddDays(7 * 13)), ContractsJsonContext.Default.PlanEnrollmentRequest);
        PlanResponse asCoach = (await Client(server, box.Coach).GetFromJsonAsync($"/v1/boxes/{box.Id}/plans/{created.Id}", ContractsJsonContext.Default.PlanResponse))!;

        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
        Assert.Equal(ErrorCodes.InvalidPlan, await ApiClient.CodeOfAsync(tooLong));
        Assert.Equal(ErrorCodes.InvalidPlan, await ApiClient.CodeOfAsync(pastItsWeeks));
        Assert.Equal(ErrorCodes.InvalidPlan, await ApiClient.CodeOfAsync(emptySession));
        Assert.Equal(ErrorCodes.InvalidPlan, await ApiClient.CodeOfAsync(notAMonday));
        Assert.Equal(ErrorCodes.InvalidPlan, await ApiClient.CodeOfAsync(tooFar));
        PlanAthleteResponse athlete = Assert.Single(asCoach.Roster!);
        Assert.Equal((s_thisMonday, 1), (athlete.StartMonday, athlete.Week));
    }

    [Fact]
    public async Task APlanOfAnotherBox_DoesNotExist_ToJoin_AndLeavingOrDeletingEndsItForToday()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        PlanResponse created = await CreateAsync(server, box, Plan());
        PlanResponse other = await CreateAsync(server, box, Plan("Otro"));
        (_, TokensResponse stranger) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");

        HttpResponseMessage byStranger = await Client(server, stranger.AccessToken).PutAsJsonAsync($"/v1/me/plans/{created.Id}", new PlanEnrollmentRequest(s_thisMonday), ContractsJsonContext.Default.PlanEnrollmentRequest);
        await JoinAsync(server, box.Athlete, created.Id, s_thisMonday);
        await JoinAsync(server, box.Athlete, other.Id, s_thisMonday);
        HttpResponseMessage left = await Client(server, box.Athlete).DeleteAsync(new Uri($"/v1/me/plans/{created.Id}", UriKind.Relative));
        HttpResponseMessage deleted = await Client(server, box.Coach).DeleteAsync(new Uri($"/v1/boxes/{box.Id}/plans/{other.Id}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, byStranger.StatusCode);
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (left.StatusCode, deleted.StatusCode));
        Assert.Empty(await TodayAsync(server, box));
    }

    private static async Task<PlanResponse> CreateAsync(ServerFactory server, Box box, PlanRequest request)
    {
        HttpResponseMessage response = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/plans", request, ContractsJsonContext.Default.PlanRequest);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.PlanResponse))!;
    }

    private static async Task<PlanResponse> JoinAsync(ServerFactory server, string token, Guid planId, DateOnly startMonday)
    {
        HttpResponseMessage response = await Client(server, token).PutAsJsonAsync($"/v1/me/plans/{planId}", new PlanEnrollmentRequest(startMonday), ContractsJsonContext.Default.PlanEnrollmentRequest);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.PlanResponse))!;
    }

    private static async Task<IReadOnlyList<PlanTodayResponse>> TodayAsync(ServerFactory server, Box box)
        => (await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/plans/today", ContractsJsonContext.Default.IReadOnlyListPlanTodayResponse))!;

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);

    private sealed record Box(Guid Id, string Coach, string Athlete)
    {
        public static async Task<Box> CreateAsync(ServerFactory server)
        {
            (Guid boxId, TokensResponse manager) = await server.BoxWithAdminAsync("Box Splitbox", "admin@box.com");
            (await server.CreateClient().WithToken(manager.AccessToken).PutAsJsonAsync($"/v1/boxes/{boxId}/time-zone", new ChangeTimeZoneRequest(DaytimeZone.Id), ContractsJsonContext.Default.ChangeTimeZoneRequest)).EnsureSuccessStatusCode();
            CreatedMemberResponse coach = await server.AddMemberAsync(boxId, manager.AccessToken, "coach@box.com", isCoach: true);
            CreatedMemberResponse athlete = await server.AddMemberAsync(boxId, manager.AccessToken, "ana@box.com");
            return new Box(
                boxId,
                (await server.FirstSignInAsync("coach@box.com", coach.TemporaryPassword!)).AccessToken,
                (await server.FirstSignInAsync("ana@box.com", athlete.TemporaryPassword!)).AccessToken);
        }
    }
}
