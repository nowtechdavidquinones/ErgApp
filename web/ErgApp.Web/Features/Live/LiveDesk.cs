using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Live;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Live;

/// <summary>
/// The coach's desk for the box's live sessions, as the app's live control: the list of open ones and of what can be
/// opened, and the one being run, with its steps, athletes, heats and screens. The page only shows it and asks it
/// to refresh every second; every rule about what can be done when lives here.
/// </summary>
public sealed class LiveDesk(Api api, Session session)
{
    public const int DefaultLanes = 6;

    /// <summary>How far back (and ahead) the WODs offered for a quick live session go.</summary>
    private const int RecentDaysBack = 42;
    private const int RecentDaysAhead = 14;

    public LiveSnapshotResponse? Live { get; private set; }

    public IReadOnlyList<LiveSummaryResponse> Open { get; private set; } = [];

    public IReadOnlyList<WodResponse> OpenWods { get; private set; } = [];

    public IReadOnlyList<WodResponse> Recent { get; private set; } = [];

    /// <summary>The box's members, for a manager to add someone without their phone.</summary>
    public IReadOnlyList<MemberResponse> Members { get; private set; } = [];

    public string Mode { get; set; } = LiveModes.Free;

    public int Lanes { get; set; } = DefaultLanes;

    public string QuickFrom { get; set; } = string.Empty;

    public string AddUser { get; set; } = string.Empty;

    public string ScreenCode { get; set; } = string.Empty;

    public bool ConfirmingClose { get; set; }

    public string? Problem { get; private set; }

    /// <summary>What happened to a session that is no longer on screen (it closed); gone once another is shown.</summary>
    public string? Notice { get; private set; }

    public bool Busy { get; private set; }

    public bool CanRun => session.Box is not null && session.CanCoach;

    private string Base => $"v1/boxes/{session.Box!.BoxId}/live";

    /// <summary>On opening the page: the lists, and straight into the session when the box has only one open.</summary>
    public async Task StartAsync()
    {
        if (!CanRun)
        {
            return;
        }

        await LoadListsAsync();
        if (Open.Count == 1)
        {
            await FollowAsync(Open[0].Id);
        }
    }

    public Task LoadListsAsync() => RunAsync(async () =>
    {
        Guid box = session.Box!.BoxId;
        Open = [.. (await api.GetAsync(Base, ContractsJsonContext.Default.IReadOnlyListLiveSummaryResponse) ?? []).Where(summary => summary.Phase != LivePhases.Closed)];
        OpenWods = [.. await api.GetAsync($"v1/boxes/{box}/wods/open", ContractsJsonContext.Default.IReadOnlyListWodResponse) ?? []];
        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        Recent = [.. (await api.GetAsync($"v1/boxes/{box}/wods?from={today.AddDays(-RecentDaysBack):yyyy-MM-dd}&to={today.AddDays(RecentDaysAhead):yyyy-MM-dd}", ContractsJsonContext.Default.IReadOnlyListWodResponse) ?? []).OrderByDescending(wod => wod.Day)];
        Members = session.CanManage
            ? [.. (await api.GetAsync($"v1/boxes/{box}/members", ContractsJsonContext.Default.IReadOnlyListMemberResponse) ?? []).OrderBy(member => member.DisplayName, StringComparer.CurrentCulture)]
            : [];
    });

    public Task OpenAsync(WodResponse wod)
    {
        ArgumentNullException.ThrowIfNull(wod);
        return ShowAnotherAsync(() => api.SendAsync(HttpMethod.Post, Base, new OpenLiveRequest(wod.Id, Mode, Mode == LiveModes.Heats ? Lanes : null), ContractsJsonContext.Default.OpenLiveRequest, ContractsJsonContext.Default.LiveSnapshotResponse));
    }

    /// <summary>A live session on another WOD's workout: an extra WOD for today, open three hours, so results count.</summary>
    public Task QuickAsync()
    {
        WodResponse? from = Recent.FirstOrDefault(wod => wod.Id.ToString() == QuickFrom);
        if (from is null)
        {
            return Task.CompletedTask;
        }

        WodRequest wod = new(DateOnly.FromDateTime(DateTime.Today), from.Title, from.Description, from.Scoring, from.TransitionsIncluded, from.TimeCapMs, from.Segments, Kind: WodKinds.Extra, Attempts: from.Attempts);
        return ShowAnotherAsync(() => api.SendAsync(HttpMethod.Post, $"{Base}/quick", new QuickLiveRequest(wod, Mode, Mode == LiveModes.Heats ? Lanes : null), ContractsJsonContext.Default.QuickLiveRequest, ContractsJsonContext.Default.LiveSnapshotResponse));
    }

    public Task FollowAsync(Guid sessionId) => ShowAnotherAsync(() => api.GetAsync($"{Base}/{sessionId}", ContractsJsonContext.Default.LiveSnapshotResponse));

    /// <summary>Back to every open session and to opening another, leaving this one running.</summary>
    public async Task BackToListAsync()
    {
        Live = null;
        Notice = null;
        ConfirmingClose = false;
        await LoadListsAsync();
    }

    /// <summary>prepare, start, finish, next or close; a closed session goes back to the list, saying so.</summary>
    public async Task StepAsync(string step)
    {
        ConfirmingClose = false;
        Notice = null;
        await ShowAsync(() => api.SendAsync<object, LiveSnapshotResponse>(HttpMethod.Post, $"{Base}/{Live!.Id}/{step}", null, null, ContractsJsonContext.Default.LiveSnapshotResponse));
        await LeaveIfClosedAsync();
    }

    /// <summary>Takes the not-ready athletes of the heat out, then starts it.</summary>
    public async Task DropAndStartAsync()
    {
        foreach (LiveAthleteResponse athlete in NotReady.Where(athlete => athlete.UserId is not null).ToList())
        {
            await ShowAsync(() => api.SendAsync<object, LiveSnapshotResponse>(HttpMethod.Delete, $"{Base}/{Live!.Id}/participants/{athlete.UserId}", null, null, ContractsJsonContext.Default.LiveSnapshotResponse));
        }

        await StepAsync(LiveSteps.Start);
    }

    public Task RemoveAsync(Guid userId) => ShowAsync(() => api.SendAsync<object, LiveSnapshotResponse>(HttpMethod.Delete, $"{Base}/{Live!.Id}/participants/{userId}", null, null, ContractsJsonContext.Default.LiveSnapshotResponse));

    public Task AddAsync()
    {
        if (!Guid.TryParse(AddUser, out Guid userId))
        {
            return Task.CompletedTask;
        }

        AddUser = string.Empty;
        return ShowAsync(() => api.SendAsync(HttpMethod.Post, $"{Base}/{Live!.Id}/participants", new LiveParticipantRequest(userId), ContractsJsonContext.Default.LiveParticipantRequest, ContractsJsonContext.Default.LiveSnapshotResponse));
    }

    /// <summary>by is <see cref="LiveHeatOrders.Order"/> or <see cref="LiveHeatOrders.Category"/>.</summary>
    public Task AutoHeatsAsync(string by) => ShowAsync(() => api.SendAsync(HttpMethod.Post, $"{Base}/{Live!.Id}/heats/auto", new LiveAutoHeatsRequest(by), ContractsJsonContext.Default.LiveAutoHeatsRequest, ContractsJsonContext.Default.LiveSnapshotResponse));

    public Task MoveToHeatAsync(Guid userId, int heat)
        => ShowAsync(() => api.SendAsync(HttpMethod.Put, $"{Base}/{Live!.Id}/heats", new LiveHeatsRequest([new LiveHeatAssignment(userId, heat)]), ContractsJsonContext.Default.LiveHeatsRequest, ContractsJsonContext.Default.LiveSnapshotResponse));

    public async Task PairAsync()
    {
        string code = ScreenCode.Trim();
        ScreenCode = string.Empty;
        await RunAsync(async () =>
        {
            await api.SendAsync<PairScreenRequest, ScreenResponse>(HttpMethod.Post, $"{Base}/{Live!.Id}/screens", new PairScreenRequest(code), ContractsJsonContext.Default.PairScreenRequest, ContractsJsonContext.Default.ScreenResponse);
            Live = await api.GetAsync($"{Base}/{Live!.Id}", ContractsJsonContext.Default.LiveSnapshotResponse);
        });
    }

    public Task DisconnectAsync(Guid screenId) => RunAsync(async () =>
    {
        await api.SendAsync(HttpMethod.Delete, $"{Base}/{Live!.Id}/screens/{screenId}");
        Live = await api.GetAsync($"{Base}/{Live!.Id}", ContractsJsonContext.Default.LiveSnapshotResponse);
    });

    /// <summary>
    /// One refresh of the session on screen (the page asks every second); quiet while something else is being sent. A
    /// session that closed, or is gone, leaves the screen; a lost connection says so and tries again next time.
    /// </summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (Live is null || Busy)
        {
            return;
        }

        try
        {
            Live = await api.GetAsync($"{Base}/{Live.Id}", ContractsJsonContext.Default.LiveSnapshotResponse, cancellationToken);
            Problem = null;
            await LeaveIfClosedAsync();
        }
        catch (ApiException problem) when (problem.Code is ErrorCodes.NotFound or ErrorCodes.LiveClosed)
        {
            Live = null;
            await LoadListsAsync();
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            Problem = WebTexts.LiveReconnecting;
        }
    }

    /// <summary>
    /// Who is in the session but not in the athletes' table: in a free session, those who joined and are not training
    /// yet (the table only has who is training). Races list everyone by heat instead.
    /// </summary>
    public IReadOnlyList<LiveHeatEntryResponse> Idle => Live is { Mode: LiveModes.Free } live
        ? [.. (live.Inside ?? []).Where(entry => live.Athletes.All(athlete => athlete.UserId != entry.UserId))]
        : [];

    /// <summary>The athletes of the heat about to start who have not said they are ready.</summary>
    public IReadOnlyList<LiveAthleteResponse> NotReady => Live is LiveSnapshotResponse live
        ? [.. live.Athletes.Where(athlete => athlete.Heat == live.CurrentHeat && !athlete.Ready)]
        : [];

    public bool IsEmpty => Live is LiveSnapshotResponse live && live.Athletes.Count == 0 && Idle.Count == 0;

    /// <summary>Members a manager can still add by hand: not suspended, accepted, and not already in.</summary>
    public IEnumerable<MemberResponse> Addable => Live is LiveSnapshotResponse live
        ? Members.Where(member => !member.IsSuspended && !member.IsPending && !IsIn(live, member.UserId))
        : [];

    /// <summary>Each step only when it makes sense, as in the app.</summary>
    public bool Can(string step) => Live is LiveSnapshotResponse live && step switch
    {
        LiveSteps.Prepare => live.Mode != LiveModes.Free && live.Phase is LivePhases.Waiting or LivePhases.HeatDone && live.Athletes.Any(athlete => athlete.Heat == live.CurrentHeat),
        LiveSteps.Start => live.Phase == LivePhases.Preparing,
        LiveSteps.Finish => live.Phase == LivePhases.Racing,
        LiveSteps.Next => live.Phase == LivePhases.HeatDone && live.CurrentHeat < live.HeatCount,
        _ => false,
    };

    public static bool IsIn(LiveSnapshotResponse live, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(live);
        return live.Athletes.Any(athlete => athlete.UserId == userId)
            || live.Heats.Any(heat => heat.Athletes.Any(entry => entry.UserId == userId))
            || (live.Inside ?? []).Any(entry => entry.UserId == userId);
    }

    public static string ModeText(string mode) => mode switch
    {
        LiveModes.Together => WebTexts.LiveModeTogether,
        LiveModes.Heats => WebTexts.LiveModeHeats,
        _ => WebTexts.LiveModeFree,
    };

    public static string PhaseText(LiveSnapshotResponse live)
    {
        ArgumentNullException.ThrowIfNull(live);
        return live.Phase switch
        {
            LivePhases.Preparing => WebTexts.LivePhasePreparing,
            LivePhases.Countdown => WebTexts.LivePhaseCountdown,
            LivePhases.Racing => WebTexts.LivePhaseRacing,
            LivePhases.HeatDone => WebTexts.LivePhaseHeatDone,
            LivePhases.Closed => WebTexts.LivePhaseClosed,
            _ => live.Mode == LiveModes.Free ? WebTexts.LivePhaseOpen : WebTexts.LivePhaseWaiting,
        };
    }

    public static string StateText(LiveAthleteResponse athlete)
    {
        ArgumentNullException.ThrowIfNull(athlete);
        return athlete.FalseStart ? WebTexts.LiveStateFalseStart
            : athlete.OverRateCap ? WebTexts.LiveStateOverCap
            : !athlete.Signal ? WebTexts.LiveStateNoSignal
            : athlete.Finished ? WebTexts.LiveStateFinished
            : athlete.Started ? WebTexts.LiveStateTraining
            : athlete.Ready ? WebTexts.LiveStateReady
            : WebTexts.LiveStateNotReady;
    }

    /// <summary>Seconds left to the start, by the server's clock.</summary>
    public static int SecondsToStart(LiveSnapshotResponse live)
    {
        ArgumentNullException.ThrowIfNull(live);
        return live.StartsAt is DateTimeOffset starts ? Math.Max(0, (int)Math.Ceiling((starts - live.ServerNow).TotalSeconds)) : 0;
    }

    private async Task LeaveIfClosedAsync()
    {
        if (Live?.Phase == LivePhases.Closed)
        {
            Notice = Text.Format(WebTexts.LiveClosedNotice, Live.Wod.Title);
            Live = null;
            await LoadListsAsync();
        }
    }

    /// <summary>Shows another session: what was said about the last one no longer applies.</summary>
    private Task ShowAnotherAsync(Func<Task<LiveSnapshotResponse?>> call)
    {
        Notice = null;
        ConfirmingClose = false;
        return ShowAsync(call);
    }

    private Task ShowAsync(Func<Task<LiveSnapshotResponse?>> call) => RunAsync(async () => Live = await call());

    private async Task RunAsync(Func<Task> action)
    {
        Busy = true;
        Problem = null;
        try
        {
            await action();
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            Problem = Problems.Of(exception);
        }
        finally
        {
            Busy = false;
        }
    }
}

/// <summary>The steps of a live session, as the API names them in its paths (the same the app sends).</summary>
public static class LiveSteps
{
    public const string Prepare = "prepare";
    public const string Start = "start";
    public const string Finish = "finish";
    public const string Next = "next";
    public const string Close = "close";
}
