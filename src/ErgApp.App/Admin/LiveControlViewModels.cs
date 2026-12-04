using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.Cloud;
using ErgApp.Application.SavedWorkouts;
using ErgApp.Domain.Workouts;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>
/// The box's live session as its coach runs it: open it with today's WOD or a quick one, choose how they start, then
/// prepare and start each start, share out the starts, add or take out athletes, pair the box's screens and close
/// it. The page reads the session every second while it is open; the server decides who may do each step.
/// </summary>
public sealed partial class LiveControlViewModel : ObservableObject, IDisposable
{
    public const int DefaultLanes = 8;

    private static readonly TimeSpan s_every = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_quickLasting = TimeSpan.FromHours(3);

    private readonly BoxAdminService _admin;
    private readonly BoxLiveControl _live;
    private readonly WorkoutLibrary _library;
    private readonly IDialogs _dialogs;
    private readonly TimeProvider _timeProvider;
    private Guid _boxId;
    private CloudLiveSnapshot? _snapshot;
    private CancellationTokenSource? _watching;

    public LiveControlViewModel(BoxAdminService admin, BoxLiveControl live, WorkoutLibrary library, IDialogs dialogs, TimeProvider timeProvider)
    {
        _admin = admin;
        _live = live;
        _library = library;
        _dialogs = dialogs;
        _timeProvider = timeProvider;
        Title = PhaseText = HeatText = PeopleText = Status = LastHeatTitle = string.Empty;
        Lanes = DefaultLanes;
        Modes =
        [
            new(() => AppResources.LiveOptionFree, (int)CloudLiveMode.Free, ChooseMode),
            new(() => AppResources.LiveOptionTogether, (int)CloudLiveMode.Together, ChooseMode),
            new(() => AppResources.LiveOptionHeats, (int)CloudLiveMode.Heats, ChooseMode),
        ];
        Modes[1].IsSelected = true;
    }

    /// <summary>How the athletes start: each one when they like, everybody at once, or by heats.</summary>
    public IReadOnlyList<OptionViewModel> Modes { get; }

    public CloudLiveMode Mode => (CloudLiveMode)Modes.First(option => option.IsSelected).Value;

    public bool ChoosesLanes => Mode == CloudLiveMode.Heats;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LanesText))]
    public partial int Lanes { get; private set; }

    public string LanesText => Localized.Format(AppResources.LiveControlLanes, Lanes);

    /// <summary>A live session is open (or just closed, showing its podium); otherwise the coach opens one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChoosing), nameof(IsRunning))]
    public partial bool HasSession { get; private set; }

    public bool IsChoosing => !HasSession;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    public partial bool IsClosed { get; private set; }

    /// <summary>Open and not closed yet: it can still be closed and screens paired with it.</summary>
    public bool IsRunning => HasSession && !IsClosed;

    [ObservableProperty]
    public partial bool IsHeats { get; private set; }

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial string Title { get; private set; }

    [ObservableProperty]
    public partial string PhaseText { get; private set; }

    [ObservableProperty]
    public partial string HeatText { get; private set; }

    [ObservableProperty]
    public partial string PeopleText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string Status { get; private set; }

    public bool HasStatus => Status.Length > 0;

    [ObservableProperty]
    public partial bool CanPrepare { get; private set; }

    [ObservableProperty]
    public partial bool CanStart { get; private set; }

    [ObservableProperty]
    public partial bool CanFinish { get; private set; }

    [ObservableProperty]
    public partial bool CanNext { get; private set; }

    /// <summary>The athletes of the start being prepared or raced (in a free session, those training now).</summary>
    public ObservableCollection<LiveLaneViewModel> Athletes { get; } = [];

    [ObservableProperty]
    public partial bool HasNobody { get; private set; }

    /// <summary>In a free session, who joined but is not training yet.</summary>
    [ObservableProperty]
    public partial string InsideText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasInside { get; private set; }

    /// <summary>Every start and who is in it, by heats.</summary>
    public ObservableCollection<string> Heats { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastHeat))]
    public partial string LastHeatTitle { get; private set; }

    public bool HasLastHeat => LastHeatTitle.Length > 0;

    public ObservableCollection<string> LastHeat { get; } = [];

    public ObservableCollection<LiveScreenViewModel> Screens { get; } = [];

    [ObservableProperty]
    public partial bool HasNoScreens { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (await _admin.MyBoxAsync(cancellationToken) is not CloudBox box)
        {
            Status = AppResources.AdminNoRole;
            return;
        }

        _boxId = box.BoxId;
        CloudReply<IReadOnlyList<CloudLiveSession>> sessions = await _live.RunAsync((api, server, token, call) => api.LiveSessionsAsync(server, token, _boxId, call), cancellationToken);
        if (!sessions.Succeeded)
        {
            Status = Problem(sessions);
            return;
        }

        IReadOnlyList<CloudLiveSession> found = sessions.Value!;
        CloudLiveSession? open = found.FirstOrDefault(session => session.IsOpen) ?? (found.Count > 0 ? found[0] : null);
        if (open is null)
        {
            Show(null);
            return;
        }

        await RefreshAsync(open.Id, cancellationToken);
    }

    /// <summary>The page is on screen: the session is read every second until it goes away.</summary>
    public void Watch()
    {
        Stop();
        _watching = new CancellationTokenSource();
        _ = WatchAsync(_watching.Token);
    }

    public void Stop()
    {
        _watching?.Cancel();
        _watching?.Dispose();
        _watching = null;
    }

    public void Dispose() => Stop();

    [RelayCommand]
    private void MoreLanes() => Lanes = Math.Min(12, Lanes + 1);

    [RelayCommand]
    private void FewerLanes() => Lanes = Math.Max(1, Lanes - 1);

    [RelayCommand]
    private async Task OpenWithWodAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        DateOnly today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        CloudReply<IReadOnlyList<CloudWod>> wods = await _admin.RunAsync((api, server, token, call) => api.WodsAsync(server, token, _boxId, today.AddDays(-1), today.AddDays(1), call), cancellationToken);
        if (!wods.Succeeded)
        {
            Status = Problem(wods);
            return;
        }

        List<CloudWod> open = [.. wods.Value!.Where(wod => wod.IsOpenAt(now) && wod.Plan is not null)];
        if (open.Count == 0)
        {
            Status = AppResources.LiveControlNoWods;
            return;
        }

        CloudWod? chosen = open.Count == 1 ? open[0] : await ChooseAsync(AppResources.LiveControlChooseWod, open, wod => wod.Title);
        if (chosen is not null)
        {
            await ApplyAsync(_live.RunAsync((api, server, token, call) => api.OpenLiveAsync(server, token, _boxId, chosen.Id, Mode, Lanes, call), cancellationToken));
        }
    }

    /// <summary>«Quick»: one of the coach's saved workouts as an extra WOD open for a few hours from now, and its live session.</summary>
    [RelayCommand]
    private async Task QuickAsync(CancellationToken cancellationToken)
    {
        List<WorkoutPlan> plans = [.. (await _library.ListAsync(cancellationToken)).Select(entry => entry.Workout.Plan)];
        if (plans.Count == 0)
        {
            Status = AppResources.LiveControlNoPlans;
            return;
        }

        WorkoutPlan? plan = await ChooseAsync(AppResources.LiveControlChoosePlan, plans, saved => saved.Name);
        if (plan is null)
        {
            return;
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        WodDraft draft = new(DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime), plan.Name, null, CloudWodKind.Extra, CloudWodAttempts.Best, now, now + s_quickLasting, plan);
        await ApplyAsync(_live.RunAsync((api, server, token, call) => api.QuickLiveAsync(server, token, _boxId, draft, Mode, Lanes, call), cancellationToken));
    }

    [RelayCommand]
    private Task PrepareAsync(CancellationToken cancellationToken) => StepAsync(LiveSteps.Prepare, cancellationToken);

    /// <summary>
    /// The start. With someone not ready (their machine not set up, or not in the workout yet) the coach decides:
    /// start anyway, or take them out and start; a broken monitor never holds the others.
    /// </summary>
    [RelayCommand]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_snapshot is not CloudLiveSnapshot snapshot)
        {
            return;
        }

        List<CloudLiveAthlete> notReady = [.. snapshot.Athletes.Where(athlete => !athlete.Ready && !athlete.Started)];
        if (notReady.Count > 0)
        {
            string names = string.Join(", ", notReady.Select(athlete => athlete.Name));
            string? choice = await _dialogs.ChooseAsync(
                Localized.Format(AppResources.LiveControlNotAllReady, notReady.Count, names),
                AppResources.Cancel,
                [AppResources.LiveControlStartAnyway, AppResources.LiveControlStartWithoutThem]);
            if (choice is null || choice == AppResources.Cancel)
            {
                return;
            }

            if (choice == AppResources.LiveControlStartWithoutThem)
            {
                foreach (CloudLiveAthlete athlete in notReady)
                {
                    CloudReply<CloudLiveSnapshot> removed = await _live.RunAsync((api, server, token, call) => api.RemoveLiveAthleteAsync(server, token, _boxId, snapshot.Id, athlete.UserId, call), cancellationToken);
                    if (!removed.Succeeded)
                    {
                        Status = Problem(removed);
                        return;
                    }
                }
            }
        }

        await StepAsync(LiveSteps.Start, cancellationToken);
    }

    [RelayCommand]
    private Task FinishAsync(CancellationToken cancellationToken) => StepAsync(LiveSteps.Finish, cancellationToken);

    [RelayCommand]
    private Task NextAsync(CancellationToken cancellationToken) => StepAsync(LiveSteps.Next, cancellationToken);

    [RelayCommand]
    private async Task CloseAsync(CancellationToken cancellationToken)
    {
        if (await _dialogs.ConfirmAsync(AppResources.LiveControlClose, AppResources.LiveControlCloseConfirm, AppResources.LiveControlClose, AppResources.Cancel))
        {
            await StepAsync(LiveSteps.Close, cancellationToken);
        }
    }

    /// <summary>After closing: back to opening a new one.</summary>
    [RelayCommand]
    private void NewSession() => Show(null);

    [RelayCommand]
    private Task AutoByOrderAsync(CancellationToken cancellationToken) => WithSessionAsync((id, cancel) => _live.RunAsync((api, server, token, call) => api.AutoHeatsAsync(server, token, _boxId, id, false, call), cancel), cancellationToken);

    [RelayCommand]
    private Task AutoByCategoryAsync(CancellationToken cancellationToken) => WithSessionAsync((id, cancel) => _live.RunAsync((api, server, token, call) => api.AutoHeatsAsync(server, token, _boxId, id, true, call), cancel), cancellationToken);

    /// <summary>A coach puts in an active member of the box who is not in yet (someone without a phone at hand).</summary>
    [RelayCommand]
    private async Task AddAthleteAsync(CancellationToken cancellationToken)
    {
        if (_snapshot is not CloudLiveSnapshot snapshot)
        {
            return;
        }

        CloudReply<IReadOnlyList<CloudMember>> members = await _admin.RunAsync((api, server, token, call) => api.MembersAsync(server, token, _boxId, call), cancellationToken);
        if (!members.Succeeded)
        {
            Status = Problem(members);
            return;
        }

        HashSet<Guid> inside = [.. snapshot.Heats.SelectMany(heat => heat.Athletes).Select(entry => entry.UserId), .. snapshot.Athletes.Select(athlete => athlete.UserId)];
        List<CloudMember> candidates = [.. members.Value!.Where(member => !member.IsSuspended && !member.IsPending && !inside.Contains(member.UserId)).OrderBy(member => member.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
        CloudMember? chosen = await ChooseAsync(AppResources.LiveControlAdd, candidates, member => member.DisplayName);
        if (chosen is not null)
        {
            await WithSessionAsync((id, cancel) => _live.RunAsync((api, server, token, call) => api.AddLiveAthleteAsync(server, token, _boxId, id, chosen.UserId, call), cancel), cancellationToken);
        }
    }

    /// <summary>The code the box's screen shows at /tv, typed by the coach: that screen can then only watch this session.</summary>
    [RelayCommand]
    private async Task PairScreenAsync(CancellationToken cancellationToken)
    {
        if (_snapshot is not CloudLiveSnapshot snapshot)
        {
            return;
        }

        string host = await _admin.ServerHostAsync(cancellationToken) ?? string.Empty;
        string? code = await _dialogs.PromptAsync(AppResources.LiveControlPairScreen, Localized.Format(AppResources.LiveControlPairPrompt, host), AppResources.LiveControlPair, AppResources.Cancel, 9);
        if (string.IsNullOrWhiteSpace(code))
        {
            return;
        }

        CloudReply<CloudLiveScreen> paired = await _live.RunAsync((api, server, token, call) => api.PairScreenAsync(server, token, _boxId, snapshot.Id, code.Trim(), call), cancellationToken);
        Status = paired.Succeeded ? AppResources.LiveControlPaired
            : paired.Code == "invalid_code" ? AppResources.LiveControlBadCode
            : Problem(paired);
        await RefreshAsync(snapshot.Id, cancellationToken);
    }

    private async Task DisconnectAsync(LiveScreenViewModel screen)
    {
        if (_snapshot is not CloudLiveSnapshot snapshot)
        {
            return;
        }

        CloudReply<bool> done = await _live.RunAsync((api, server, token, call) => api.DisconnectScreenAsync(server, token, _boxId, snapshot.Id, screen.Id, call), CancellationToken.None);
        Status = done.Succeeded ? string.Empty : Problem(done);
        await RefreshAsync(snapshot.Id, CancellationToken.None);
    }

    private async Task RemoveAsync(LiveLaneViewModel athlete)
    {
        if (await _dialogs.ConfirmAsync(AppResources.LiveControlRemove, Localized.Format(AppResources.LiveControlRemoveConfirm, athlete.Name), AppResources.LiveControlRemove, AppResources.Cancel))
        {
            await WithSessionAsync((id, cancel) => _live.RunAsync((api, server, token, call) => api.RemoveLiveAthleteAsync(server, token, _boxId, id, athlete.UserId, call), cancel), CancellationToken.None);
        }
    }

    /// <summary>By heats: another start for this athlete, one still to come.</summary>
    private async Task MoveAsync(LiveLaneViewModel athlete)
    {
        if (_snapshot is not CloudLiveSnapshot snapshot)
        {
            return;
        }

        int first = snapshot.Phase is CloudLivePhase.Waiting or CloudLivePhase.Preparing ? snapshot.CurrentHeat : snapshot.CurrentHeat + 1;
        List<int> heats = [.. Enumerable.Range(first, Math.Max(1, snapshot.HeatCount - first + 2)).Where(heat => heat != athlete.Heat)];
        int? heat = await ChooseAsync(AppResources.LiveControlChooseHeat, heats.Select(number => (int?)number).ToList(), number => Localized.Format(AppResources.LiveControlHeatOption, number!.Value));
        if (heat is int to)
        {
            await WithSessionAsync((id, cancel) => _live.RunAsync((api, server, token, call) => api.AssignHeatsAsync(server, token, _boxId, id, [(athlete.UserId, to)], call), cancel), CancellationToken.None);
        }
    }

    private void ChooseMode(OptionViewModel chosen)
    {
        foreach (OptionViewModel option in Modes)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }

        OnPropertyChanged(nameof(Mode));
        OnPropertyChanged(nameof(ChoosesLanes));
    }

    private async Task WatchAsync(CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(s_every, _timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (_snapshot is { IsClosed: false } snapshot && !IsBusy)
                {
                    await RefreshAsync(snapshot.Id, cancellationToken, quiet: true);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private Task StepAsync(string step, CancellationToken cancellationToken)
        => WithSessionAsync((id, cancel) => _live.RunAsync((api, server, token, call) => api.LiveStepAsync(server, token, _boxId, id, step, call), cancel), cancellationToken);

    private async Task WithSessionAsync(Func<Guid, CancellationToken, Task<CloudReply<CloudLiveSnapshot>>> action, CancellationToken cancellationToken)
    {
        if (_snapshot is CloudLiveSnapshot snapshot)
        {
            await ApplyAsync(action(snapshot.Id, cancellationToken));
        }
    }

    private async Task ApplyAsync(Task<CloudReply<CloudLiveSnapshot>> call)
    {
        IsBusy = true;
        try
        {
            CloudReply<CloudLiveSnapshot> reply = await call;
            if (reply.Succeeded)
            {
                Status = string.Empty;
                Show(reply.Value);
            }
            else
            {
                Status = Problem(reply);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshAsync(Guid sessionId, CancellationToken cancellationToken, bool quiet = false)
    {
        CloudReply<CloudLiveSnapshot> reply = await _live.RunAsync((api, server, token, call) => api.LiveAsync(server, token, _boxId, sessionId, call), cancellationToken);
        if (reply.Succeeded)
        {
            Show(reply.Value);
        }
        else if (reply.Code == "not_found")
        {
            // Forgotten by the server (a while after closing, or a restart): open a new one.
            Show(null);
        }
        else if (!quiet)
        {
            Status = Problem(reply);
        }
    }

    private void Show(CloudLiveSnapshot? snapshot)
    {
        _snapshot = snapshot;
        HasSession = snapshot is not null;
        Athletes.Clear();
        Heats.Clear();
        LastHeat.Clear();
        Screens.Clear();
        if (snapshot is null)
        {
            Title = PhaseText = HeatText = PeopleText = LastHeatTitle = InsideText = string.Empty;
            IsClosed = IsHeats = CanPrepare = CanStart = CanFinish = CanNext = HasNobody = HasNoScreens = HasInside = false;
            return;
        }

        CloudLivePhase phase = snapshot.Phase;
        bool coachStart = snapshot.Mode != CloudLiveMode.Free;
        Title = snapshot.WodTitle;
        IsClosed = snapshot.IsClosed;
        IsHeats = snapshot.Mode == CloudLiveMode.Heats && !snapshot.IsClosed;
        PhaseText = PhaseOf(snapshot);
        HeatText = snapshot.Mode == CloudLiveMode.Heats ? Localized.Format(AppResources.LiveControlHeat, snapshot.CurrentHeat, snapshot.HeatCount) : ModeOf(snapshot.Mode);
        PeopleText = Localized.Format(AppResources.LiveControlPeople, snapshot.Participants);
        CanPrepare = coachStart && !snapshot.IsClosed && !(snapshot.Mode == CloudLiveMode.Heats && phase == CloudLivePhase.HeatDone);
        CanStart = coachStart && phase is CloudLivePhase.Waiting or CloudLivePhase.Preparing && snapshot.Athletes.Count > 0;
        CanFinish = coachStart && phase is CloudLivePhase.Countdown or CloudLivePhase.Racing;
        CanNext = snapshot.Mode == CloudLiveMode.Heats && phase is not (CloudLivePhase.Countdown or CloudLivePhase.Racing or CloudLivePhase.Closed) && snapshot.CurrentHeat < snapshot.HeatCount;
        foreach (CloudLiveAthlete athlete in snapshot.Athletes.OrderBy(athlete => athlete.Lane))
        {
            Athletes.Add(new LiveLaneViewModel(athlete, phase, snapshot.Mode == CloudLiveMode.Heats && !snapshot.IsClosed, RemoveAsync, MoveAsync));
        }

        // In a free session only who is training shows above; the rest of who is inside is named here, so the coach
        // sees everyone who joined.
        HashSet<Guid> training = [.. snapshot.Athletes.Select(athlete => athlete.UserId)];
        List<string> idle = [.. snapshot.Inside.Where(entry => !training.Contains(entry.UserId)).Select(entry => entry.Name)];
        InsideText = snapshot.Mode == CloudLiveMode.Free && idle.Count > 0 && !snapshot.IsClosed
            ? Localized.Format(AppResources.LiveControlInsideIdle, string.Join(", ", idle))
            : string.Empty;
        HasInside = InsideText.Length > 0;
        HasNobody = Athletes.Count == 0 && !HasInside && !snapshot.IsClosed;
        if (snapshot.Mode == CloudLiveMode.Heats)
        {
            foreach (CloudLiveHeat heat in snapshot.Heats)
            {
                string names = heat.Athletes.Count == 0 ? "—" : string.Join(", ", heat.Athletes.Select(entry => entry.Name));
                Heats.Add($"{(heat.Done ? "✓ " : heat.Number == snapshot.CurrentHeat ? "▶ " : string.Empty)}{Localized.Format(AppResources.LiveControlHeatLine, heat.Number, names)}");
            }
        }

        LastHeatTitle = snapshot.LastHeat is { Places.Count: > 0 } last ? Localized.Format(AppResources.LiveControlLastHeat, last.Number) : string.Empty;
        foreach (CloudLivePlace place in snapshot.LastHeat?.Places ?? [])
        {
            string result = place.Finished ? WorkoutFormat.Time(TimeSpan.FromMilliseconds(place.ElapsedMs)) : $"{place.Meters.ToString("N0", CultureInfo.CurrentCulture)} m";
            LastHeat.Add($"{(place.Position > 0 ? place.Position.ToString(CultureInfo.CurrentCulture) : "—")}. {place.Name} · {result}{(place.FalseStart ? $" · {AppResources.LiveControlFalseStart}" : string.Empty)}");
        }

        foreach (CloudLiveScreen screen in snapshot.Screens)
        {
            Screens.Add(new LiveScreenViewModel(screen, DisconnectAsync));
        }

        HasNoScreens = Screens.Count == 0 && !snapshot.IsClosed;
    }

    private static string PhaseOf(CloudLiveSnapshot snapshot) => snapshot.Phase switch
    {
        CloudLivePhase.Preparing => AppResources.LiveControlPreparing,
        CloudLivePhase.Countdown when snapshot.StartsAt is DateTimeOffset startsAt => Localized.Format(AppResources.LiveControlCountdown, Math.Max(0, (int)Math.Ceiling((startsAt - snapshot.ServerNow).TotalSeconds))),
        CloudLivePhase.Countdown or CloudLivePhase.Racing => AppResources.LiveControlRacing,
        CloudLivePhase.HeatDone => AppResources.LiveControlHeatDone,
        CloudLivePhase.Closed => AppResources.LiveControlClosedText,
        _ => snapshot.Mode == CloudLiveMode.Free ? AppResources.LiveControlFreeOpen : AppResources.LiveControlWaiting,
    };

    private static string ModeOf(CloudLiveMode mode) => mode switch
    {
        CloudLiveMode.Together => AppResources.LiveOptionTogether,
        CloudLiveMode.Heats => AppResources.LiveOptionHeats,
        _ => AppResources.LiveOptionFree,
    };

    private static string Problem<T>(CloudReply<T> reply) => reply.Code switch
    {
        "live_state" => AppResources.LiveControlWrongStep,
        "live_full" => AppResources.LiveControlFull,
        "live_closed" => AppResources.LiveControlClosedText,
        "invalid_live" => AppResources.LiveControlInvalid,
        _ => AdminText.Of(reply),
    };

    private async Task<T?> ChooseAsync<T>(string title, IReadOnlyList<T> options, Func<T, string> label)
    {
        if (options.Count == 0)
        {
            return default;
        }

        List<string> labels = [.. options.Select((option, index) => $"{index + 1}. {label(option)}")];
        string? picked = await _dialogs.ChooseAsync(title, AppResources.Cancel, labels);
        int at = picked is null ? -1 : labels.IndexOf(picked);
        return at >= 0 ? options[at] : default;
    }
}

/// <summary>An athlete of the start as the coach follows them: lane, place, ready, numbers, and what can be done with them.</summary>
public sealed partial class LiveLaneViewModel
{
    private readonly Func<LiveLaneViewModel, Task> _remove;
    private readonly Func<LiveLaneViewModel, Task> _move;

    public LiveLaneViewModel(CloudLiveAthlete athlete, CloudLivePhase phase, bool canMove, Func<LiveLaneViewModel, Task> remove, Func<LiveLaneViewModel, Task> move)
    {
        ArgumentNullException.ThrowIfNull(athlete);
        _remove = remove;
        _move = move;
        UserId = athlete.UserId;
        Name = athlete.Name;
        Heat = athlete.Heat;
        LaneText = athlete.Lane.ToString(CultureInfo.CurrentCulture);
        PositionText = athlete.Position > 0 ? athlete.Position.ToString(CultureInfo.CurrentCulture) : string.Empty;
        CanMove = canMove && phase is CloudLivePhase.Waiting or CloudLivePhase.Preparing;
        IsWarning = athlete.FalseStart || athlete.OverRateCap;
        List<string> notes = [];
        if (athlete.FalseStart)
        {
            notes.Add(AppResources.LiveControlFalseStart);
        }

        if (athlete.Finished)
        {
            notes.Add(Localized.Format(AppResources.LiveControlFinished, WorkoutFormat.Time(TimeSpan.FromMilliseconds(athlete.ElapsedMs))));
        }
        else if (athlete.Started)
        {
            notes.Add(athlete.Machine is null && athlete.Station is string station ? station : $"{athlete.Meters.ToString("N0", CultureInfo.CurrentCulture)} m");
            if (athlete.PaceMs is int pace)
            {
                notes.Add(WorkoutFormat.Time(TimeSpan.FromMilliseconds(pace)));
            }

            if (!athlete.Signal)
            {
                notes.Add(AppResources.LiveControlNoSignal);
            }
        }
        else if (phase is CloudLivePhase.Waiting or CloudLivePhase.Preparing or CloudLivePhase.Countdown)
        {
            // In the workout screen (sending) but the machine not set up yet; or not in it at all.
            notes.Add(athlete.Ready ? $"✓ {AppResources.LiveControlReady}" : athlete.Signal ? AppResources.LiveControlConnecting : AppResources.LiveControlNotReady);
        }

        if (athlete.OverRateCap)
        {
            notes.Add(AppResources.LiveControlRateCap);
        }

        Detail = string.Join(" · ", notes);
    }

    public Guid UserId { get; }

    public string Name { get; }

    public int Heat { get; }

    public string LaneText { get; }

    public string PositionText { get; }

    public string Detail { get; }

    /// <summary>A false start or a stroke rate over the cap: shown in red.</summary>
    public bool IsWarning { get; }

    public bool CanMove { get; }

    [RelayCommand]
    private Task RemoveAsync() => _remove(this);

    [RelayCommand]
    private Task MoveAsync() => _move(this);
}

/// <summary>A box screen paired with the session, with how to disconnect it.</summary>
public sealed partial class LiveScreenViewModel
{
    private readonly Func<LiveScreenViewModel, Task> _disconnect;

    public LiveScreenViewModel(CloudLiveScreen screen, Func<LiveScreenViewModel, Task> disconnect)
    {
        ArgumentNullException.ThrowIfNull(screen);
        _disconnect = disconnect;
        Id = screen.Id;
        Text = Localized.Format(AppResources.LiveControlScreenItem, screen.PairedAt.ToLocalTime().ToString("t", CultureInfo.CurrentCulture));
    }

    public Guid Id { get; }

    public string Text { get; }

    [RelayCommand]
    private Task DisconnectAsync() => _disconnect(this);
}
