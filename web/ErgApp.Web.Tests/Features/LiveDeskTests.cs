using System.Net;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Live;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Web.Features.Live;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Features;

public sealed class LiveDeskTests
{
    private static readonly Guid s_session = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid s_ana = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid s_bru = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");

    private static Panel WithLists(bool manager = false, params LiveSummaryResponse[] open)
    {
        Panel panel = new(manager: manager);
        string today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string from = DateOnly.FromDateTime(DateTime.Today).AddDays(-42).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string to = DateOnly.FromDateTime(DateTime.Today).AddDays(14).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        panel.Server
            .On(HttpMethod.Get, Panel.Box("live"), open.ToList() as IReadOnlyList<LiveSummaryResponse>, ContractsJsonContext.Default.IReadOnlyListLiveSummaryResponse)
            .On(HttpMethod.Get, Panel.Box("wods/open"), [Make.Wod()], ContractsJsonContext.Default.IReadOnlyListWodResponse)
            .On(HttpMethod.Get, Panel.Box($"wods?from={from}&to={to}"), [Make.Wod()], ContractsJsonContext.Default.IReadOnlyListWodResponse)
            .On(HttpMethod.Get, Panel.Box("members"), [Make.Member(s_ana, "Ana"), Make.Member(s_bru, "Bru"), Make.Member(Guid.NewGuid(), "Suspendida", suspended: true)], ContractsJsonContext.Default.IReadOnlyListMemberResponse);
        _ = today;
        return panel;
    }

    [Fact]
    public async Task InAFreeSession_WhoJoinedButIsNotTrainingYet_IsStillOnTheDesk()
    {
        using Panel panel = WithLists(open: Make.Summary(s_session));
        panel.Server.On(HttpMethod.Get, Panel.Box($"live/{s_session}"),
            Make.Live(s_session, athletes: [Make.Athlete(s_ana, "Ana", started: true, meters: 240)], inside: [Make.Entry(s_ana, "Ana"), Make.Entry(s_bru, "Bru")]),
            ContractsJsonContext.Default.LiveSnapshotResponse);
        LiveDesk desk = new(panel.Api, panel.Session);

        await desk.StartAsync();

        Assert.Equal(s_session, desk.Live!.Id);
        LiveHeatEntryResponse idle = Assert.Single(desk.Idle);
        Assert.Equal("Bru", idle.Name);
        Assert.False(desk.IsEmpty);
    }

    [Fact]
    public async Task AnOlderServer_WithoutTheInsideList_LeavesNobodyIdle()
    {
        using Panel panel = WithLists(open: Make.Summary(s_session));
        panel.Server.On(HttpMethod.Get, Panel.Box($"live/{s_session}"), Make.Live(s_session), ContractsJsonContext.Default.LiveSnapshotResponse);
        LiveDesk desk = new(panel.Api, panel.Session);

        await desk.StartAsync();

        Assert.Empty(desk.Idle);
        Assert.True(desk.IsEmpty);
    }

    [Fact]
    public async Task WithSeveralOpen_TheDeskStaysOnTheList_AndClosedOnesAreLeftOut()
    {
        using Panel panel = WithLists(false, Make.Summary(Guid.NewGuid()), Make.Summary(Guid.NewGuid(), title: "Otro"), Make.Summary(Guid.NewGuid(), LivePhases.Closed));
        LiveDesk desk = new(panel.Api, panel.Session);

        await desk.StartAsync();

        Assert.Null(desk.Live);
        Assert.Equal(2, desk.Open.Count);
    }

    [Fact]
    public async Task ClosingASession_GoesBackToTheList_SayingSo_UntilAnotherIsShown()
    {
        using Panel panel = WithLists(open: Make.Summary(s_session));
        panel.Server
            .On(HttpMethod.Get, Panel.Box($"live/{s_session}"), Make.Live(s_session), ContractsJsonContext.Default.LiveSnapshotResponse)
            .On(HttpMethod.Post, Panel.Box($"live/{s_session}/close"), Make.Live(s_session, phase: LivePhases.Closed, title: "Compromiser"), ContractsJsonContext.Default.LiveSnapshotResponse);
        LiveDesk desk = new(panel.Api, panel.Session);
        await desk.StartAsync();

        desk.ConfirmingClose = true;
        await desk.StepAsync(LiveSteps.Close);
        string? said = desk.Notice;
        await desk.FollowAsync(s_session);

        Assert.StartsWith("Directo «Compromiser» cerrado", said, StringComparison.Ordinal);
        Assert.Null(desk.Notice);
        Assert.False(desk.ConfirmingClose);
        Assert.Equal(2, panel.Server.Count(HttpMethod.Get, Panel.Box("live")));
    }

    [Fact]
    public async Task BackToTheList_LeavesTheSessionRunning()
    {
        using Panel panel = WithLists(open: Make.Summary(s_session));
        panel.Server.On(HttpMethod.Get, Panel.Box($"live/{s_session}"), Make.Live(s_session), ContractsJsonContext.Default.LiveSnapshotResponse);
        LiveDesk desk = new(panel.Api, panel.Session);
        await desk.StartAsync();

        await desk.BackToListAsync();

        Assert.Null(desk.Live);
        Assert.Single(desk.Open);
        Assert.DoesNotContain(panel.Server.Requests, request => request.Path.EndsWith("/close", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Steps_OnlyWhenTheyMakeSense()
    {
        using Panel panel = WithLists(open: Make.Summary(s_session));
        LiveSnapshotResponse waitingRace = Make.Live(s_session, LiveModes.Heats, athletes: [Make.Athlete(s_ana, "Ana")], heatCount: 2);
        panel.Server.On(HttpMethod.Get, Panel.Box($"live/{s_session}"), waitingRace, ContractsJsonContext.Default.LiveSnapshotResponse);
        LiveDesk desk = new(panel.Api, panel.Session);
        await desk.StartAsync();
        bool[] waiting = [desk.Can(LiveSteps.Prepare), desk.Can(LiveSteps.Start), desk.Can(LiveSteps.Finish), desk.Can(LiveSteps.Next)];

        panel.Server.On(HttpMethod.Get, Panel.Box($"live/{s_session}"), waitingRace with { Phase = LivePhases.HeatDone }, ContractsJsonContext.Default.LiveSnapshotResponse);
        await desk.RefreshAsync(CancellationToken.None);
        bool[] done = [desk.Can(LiveSteps.Prepare), desk.Can(LiveSteps.Start), desk.Can(LiveSteps.Finish), desk.Can(LiveSteps.Next)];

        Assert.Equal([true, false, false, false], waiting);
        Assert.Equal([true, false, false, true], done);
    }

    [Fact]
    public async Task DroppingWhoIsNotReady_TakesThemOut_ThenStarts()
    {
        using Panel panel = WithLists(open: Make.Summary(s_session));
        LiveSnapshotResponse preparing = Make.Live(s_session, LiveModes.Together, LivePhases.Preparing, athletes: [Make.Athlete(s_ana, "Ana", ready: true), Make.Athlete(s_bru, "Bru")]);
        panel.Server
            .On(HttpMethod.Get, Panel.Box($"live/{s_session}"), preparing, ContractsJsonContext.Default.LiveSnapshotResponse)
            .On(HttpMethod.Delete, Panel.Box($"live/{s_session}/participants/{s_bru}"), preparing with { Athletes = [preparing.Athletes[0]] }, ContractsJsonContext.Default.LiveSnapshotResponse)
            .On(HttpMethod.Post, Panel.Box($"live/{s_session}/start"), preparing with { Phase = LivePhases.Countdown }, ContractsJsonContext.Default.LiveSnapshotResponse);
        LiveDesk desk = new(panel.Api, panel.Session);
        await desk.StartAsync();

        Assert.Equal("Bru", Assert.Single(desk.NotReady).Name);
        await desk.DropAndStartAsync();

        string[] sent = [.. panel.Server.Requests.Where(request => request.Method != HttpMethod.Get).Select(request => $"{request.Method} {request.Path}")];
        Assert.Equal([$"DELETE {Panel.Box($"live/{s_session}/participants/{s_bru}")}", $"POST {Panel.Box($"live/{s_session}/start")}"], sent);
        Assert.Equal(LivePhases.Countdown, desk.Live!.Phase);
    }

    [Fact]
    public async Task ASessionThatIsGone_LeavesTheScreen_AndALostConnectionSaysItIsRetrying()
    {
        using Panel panel = WithLists(open: Make.Summary(s_session));
        panel.Server.On(HttpMethod.Get, Panel.Box($"live/{s_session}"), Make.Live(s_session), ContractsJsonContext.Default.LiveSnapshotResponse);
        LiveDesk desk = new(panel.Api, panel.Session);
        await desk.StartAsync();

        panel.Server.On(HttpMethod.Get, Panel.Box($"live/{s_session}"), _ => throw new HttpRequestException("down"));
        await desk.RefreshAsync(CancellationToken.None);
        string? retrying = desk.Problem;
        panel.Server.Problem(HttpMethod.Get, Panel.Box($"live/{s_session}"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await desk.RefreshAsync(CancellationToken.None);

        Assert.Equal("Sin conexión con el directo: reintentando…", retrying);
        Assert.Null(desk.Live);
    }

    [Fact]
    public async Task AManager_CanAddMembersByHand_WhoAreNotInAlreadyNorSuspended_ACoachIsNotOffered()
    {
        using Panel manager = WithLists(manager: true, open: Make.Summary(s_session));
        manager.Server.On(HttpMethod.Get, Panel.Box($"live/{s_session}"), Make.Live(s_session, inside: [Make.Entry(s_ana, "Ana")]), ContractsJsonContext.Default.LiveSnapshotResponse);
        LiveDesk managing = new(manager.Api, manager.Session);
        using Panel coach = WithLists(open: Make.Summary(s_session));
        coach.Server.On(HttpMethod.Get, Panel.Box($"live/{s_session}"), Make.Live(s_session), ContractsJsonContext.Default.LiveSnapshotResponse);
        LiveDesk coaching = new(coach.Api, coach.Session);

        await managing.StartAsync();
        await coaching.StartAsync();

        Assert.Equal(["Bru"], managing.Addable.Select(member => member.DisplayName));
        Assert.Empty(coaching.Members);
        Assert.Equal(0, coach.Server.Count(HttpMethod.Get, Panel.Box("members")));
    }

    [Fact]
    public async Task AQuickSession_IsAnExtraWodForToday_OnTheChosenWorkout()
    {
        using Panel panel = WithLists();
        LiveDesk desk = new(panel.Api, panel.Session);
        await desk.StartAsync();
        WodResponse source = desk.Recent[0];
        Guid quick = Guid.NewGuid();
        panel.Server.On(HttpMethod.Post, Panel.Box("live/quick"), Make.Live(quick, LiveModes.Heats), ContractsJsonContext.Default.LiveSnapshotResponse);

        desk.Mode = LiveModes.Heats;
        desk.Lanes = 4;
        desk.QuickFrom = source.Id.ToString();
        await desk.QuickAsync();

        string body = panel.Server.Requests[^1].Body;
        Assert.Contains("\"kind\":\"extra\"", body, StringComparison.Ordinal);
        Assert.Contains("\"lanes\":4", body, StringComparison.Ordinal);
        Assert.Equal(quick, desk.Live!.Id);
    }

    [Fact]
    public void WithoutCoaching_TheDeskDoesNothing()
    {
        using Panel athleteOnly = new(coach: false);
        LiveDesk desk = new(athleteOnly.Api, athleteOnly.Session);

        Assert.False(desk.CanRun);
    }
}
