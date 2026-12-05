using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Bluetooth;
using ErgApp.App.Navigation;
using ErgApp.App.Settings;
using ErgApp.App.Sharing;
using ErgApp.Application.Cloud;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Ergs;
using ErgApp.Application.HeartRate;
using ErgApp.Application.SavedWorkouts;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.Workout;

public sealed partial class WorkoutViewModel : ObservableObject
{
    private readonly TimeProvider _timeProvider;
    private readonly IHeartRateSettings _heartRateSettings;
    private readonly RunWorkout _runWorkout;
    private readonly INavigator _navigator;
    private readonly IWorkoutFeedback _feedback;
    private readonly WorkoutVoice? _voice;
    private readonly IStartSettings _startSettings;
    private readonly IWorkoutKeepAlive _keepAlive;
    private readonly WorkoutLibrary _library;
    private readonly ILiveViewSettings _liveViewSettings;
    private readonly ILogger<WorkoutViewModel> _logger;
    private WorkoutStart? _start;
    private readonly SortedSet<string> _reconnectingErgs = [];
    private readonly ResultSharing _sharing;
    private readonly ICompletedWorkoutRepository _history;
    private readonly IDialogs _dialogs;
    private readonly BoxLive _boxLive;
    private readonly IPowerSettings _powerSettings;
    private readonly LiveBroadcast _broadcast;
    private ManualSteps? _manualSteps;
    private LiveSampleBuilder? _liveSample;
    private bool _restartForLive;
    private bool _stayOnLivePage;

    public WorkoutViewModel(
        ErgSearch search,
        RunWorkout runWorkout,
        TimeProvider timeProvider,
        INavigator navigator,
        IWorkoutFeedback feedback,
        IStartSettings startSettings,
        IWorkoutKeepAlive keepAlive,
        WorkoutLibrary library,
        ILiveViewSettings liveViewSettings,
        ResultSharing sharing,
        ICompletedWorkoutRepository history,
        IDialogs dialogs,
        HeartRateSource heartRate,
        IHeartRateSettings heartRateSettings,
        IPowerSettings powerSettings,
        BoxLive boxLive,
        LiveBroadcast broadcast,
        ILogger<WorkoutViewModel> logger,
        WorkoutVoice? voice = null)
    {
        _boxLive = boxLive;
        _powerSettings = powerSettings;
        _broadcast = broadcast;
        _history = history;
        _dialogs = dialogs;
        _sharing = sharing;
        _liveViewSettings = liveViewSettings;
        _library = library;
        _keepAlive = keepAlive;
        _logger = logger;
        _startSettings = startSettings;
        _timeProvider = timeProvider;
        _heartRateSettings = heartRateSettings;
        _runWorkout = runWorkout;
        _navigator = navigator;
        _feedback = feedback;
        _voice = voice;
        Editor = new WorkoutEditorViewModel();
        Extras = new RunExtrasViewModel(history, heartRate, heartRateSettings, timeProvider);
        Machines = new MachineChoiceViewModel(search);
        Machines.Changed += (_, _) => StartCommand.NotifyCanExecuteChanged();
        Editor.PlanChanged += OnPlanChanged;
        Live.Guides.OffTarget += (_, _) => _feedback.OffTarget();
        Status = AppResources.MachinesInitialStatus;
        LastResultText = string.Empty;
        ConnectionNotice = string.Empty;
        EditorTitle = AppResources.EditorNewTitle;
        EditorNotice = string.Empty;
    }

    public WorkoutEditorViewModel Editor { get; }

    /// <summary>The earlier run to race against and the heart rate strap, chosen before the start.</summary>
    public RunExtrasViewModel Extras { get; }

    /// <summary>The result just finished, as an image to WhatsApp, Instagram…</summary>
    [RelayCommand]
    private Task ShareResultAsync(CancellationToken cancellationToken)
        => Summary.Workout is { } workout ? _sharing.ShareAsync(workout, cancellationToken) : Task.CompletedTask;

    public LiveWorkoutViewModel Live { get; } = new();

    /// <summary>The box's live session the athlete joined for this WOD: a line on the live screen and the coach's start.</summary>
    public BoxLiveViewModel Box { get; } = new();

    public WorkoutSummaryViewModel Summary { get; } = new();

    /// <summary>The PM5 each machine of the workout uses.</summary>
    public MachineChoiceViewModel Machines { get; }

    /// <summary>The workout has something done on a machine, so there are PM5s to look for; a WOD of burpees and runs has none.</summary>
    public bool NeedsMachines => Editor.Plan?.UsesMachines ?? true;

    public bool IsWithoutMachines => !NeedsMachines;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotRunning))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IsRunning { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    public partial string LastResultText { get; set; }

    [ObservableProperty]
    public partial string ConnectionNotice { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; private set; }

    /// <summary>A short note under the editor, such as that the workout was saved.</summary>
    [ObservableProperty]
    public partial string EditorNotice { get; private set; }

    /// <summary>The notice shows as a banner at the top of the editor; a saved one goes away by itself after a few seconds.</summary>
    [ObservableProperty]
    public partial bool ShowsEditorNotice { get; private set; }

    [ObservableProperty]
    public partial bool EditorNoticeIsError { get; private set; }

    /// <summary>The Save button shows that the workout was saved.</summary>
    [ObservableProperty]
    public partial bool JustSaved { get; private set; }

    public bool IsNotRunning => !IsRunning;

    /// <summary>The box's WOD the next run is for; empty for the athlete's own workouts.</summary>
    public WodLink? Wod { get; private set; }

    /// <summary>The contest between friends the next run is for; empty for the athlete's own workouts.</summary>
    public ContestLink? Contest { get; private set; }

    /// <summary>The next run of the WOD is done scaled, not as prescribed.</summary>
    public bool Scaled { get; private set; }

    /// <summary>
    /// The box's WOD, to be done as the coach planned it: it goes straight to the machines and is never opened in the
    /// editor. The result is sent with the WOD, scaled if the athlete said so.
    /// </summary>
    public void StartWod(CloudWod wod, bool scaled = false)
    {
        ArgumentNullException.ThrowIfNull(wod);
        Editor.Load(wod.Plan ?? throw new ArgumentException("This WOD cannot be run by this version.", nameof(wod)));
        Show(wod.Title);
        Wod = new WodLink(wod.Id, wod.BoxId, wod.Title);
        Scaled = scaled;
    }

    /// <summary>The WOD started is done inside the box's live session the athlete joined: the screen shows them as they train.</summary>
    public void UseLive(CloudLiveState joined)
    {
        ArgumentNullException.ThrowIfNull(joined);
        if (Wod?.WodId == joined.WodId)
        {
            Box.Join(joined);
        }
    }

    /// <summary>A contest between friends, done as its creator set it, straight to the machines; the result goes with it.</summary>
    public void StartContest(CloudContest contest)
    {
        ArgumentNullException.ThrowIfNull(contest);
        Editor.Load(contest.Plan ?? throw new ArgumentException("This contest cannot be run by this version.", nameof(contest)));
        Show(contest.Title);
        Contest = new ContestLink(contest.Id, contest.Title);
    }

    /// <summary>An old workout done again as it was, straight to the machines, as the athlete's own.</summary>
    public void Repeat(WorkoutPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Editor.Load(plan);
        Show(plan.Name);
    }

    /// <summary>An old workout done again, racing against that very run of it (ErgZone's ReRow).</summary>
    public void RaceAgainst(CompletedWorkout earlier)
    {
        ArgumentNullException.ThrowIfNull(earlier);
        Repeat(earlier.Plan);
        Extras.RaceAgainst(earlier);
    }

    /// <summary>Before the start: the earlier run to race against, and the heart rate strap that will be used.</summary>
    [RelayCommand]
    private Task PrepareRunAsync(CancellationToken cancellationToken)
    {
        if (!IsRunning && !Machines.IsComplete)
        {
            // Said again in the app's language of now (it may have changed since the workout screen was made).
            Status = AppResources.MachinesInitialStatus;
        }

        return Extras.PrepareAsync(Editor.Plan, isShared: Wod is not null || Contest is not null, cancellationToken);
    }

    /// <summary>The strap connects while the machines do; if it cannot, the athlete is told and the workout goes on.</summary>
    private async Task TellIfStrapMissingAsync(Task<bool> strap)
    {
        if (!await strap && IsRunning)
        {
            ConnectionNotice = string.Join(Environment.NewLine, new[] { ConnectionNotice, AppResources.HeartRateNotConnected }.Where(line => line.Length > 0));
        }
    }

    /// <summary>The cards' figures again, after the athlete changed them (from the workout screen before starting).</summary>
    public void RefreshFigures() => Live.UseFigures(_liveViewSettings.Figures);

    [RelayCommand]
    private Task ChooseFiguresAsync() => _navigator.GoToAsync(Routes.LiveFigures);

    /// <summary>A blank workout in the editor.</summary>
    public void NewWorkout()
    {
        Editor.New();
        Show(AppResources.EditorNewTitle);
    }

    /// <summary>A template or an old workout as the start of a new one, which saving keeps apart from the original.</summary>
    public void StartFrom(WorkoutPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Editor.Load(plan.CopyAs(WorkoutPlanId.New(), plan.Name));
        Show(AppResources.EditorNewTitle);
    }

    /// <summary>A saved workout in the editor: saving it again replaces it.</summary>
    public void Edit(WorkoutPlan plan)
    {
        Editor.Load(plan);
        Show(AppResources.EditorEditTitle);
    }

    private void Show(string title)
    {
        Extras.Forget();
        Box.Forget();
        Wod = null;
        Contest = null;
        Scaled = false;
        EditorTitle = title;
        EditorNotice = string.Empty;
        ShowsEditorNotice = false;
        JustSaved = false;
    }

    [RelayCommand(CanExecute = nameof(HasPlan))]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        WorkoutPlan plan = Editor.Plan!;
        try
        {
            await _library.SaveAsync(plan, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            LogSaveFailed(_logger, exception);
            EditorNotice = AppResources.EditorSaveFailed;
            EditorNoticeIsError = true;
            ShowsEditorNotice = true;
            return;
        }

        EditorTitle = AppResources.EditorEditTitle;
        EditorNotice = Localized.Format(AppResources.EditorSaved, plan.Name);
        EditorNoticeIsError = false;
        ShowsEditorNotice = true;
        JustSaved = true;
        _feedback.Confirm();
        await Task.Delay(TimeSpan.FromSeconds(3), _timeProvider, CancellationToken.None);
        ShowsEditorNotice = false;
        JustSaved = false;
    }

    [RelayCommand]
    private Task BackAsync() => _navigator.GoToAsync("..");

    [RelayCommand]
    private void ShowTable() => ChooseLiveView(table: true);

    [RelayCommand]
    private void ShowCards() => ChooseLiveView(table: false);

    /// <summary>The strokes page: for a look at the technique now and then, so it is not remembered for the next workout.</summary>
    [RelayCommand]
    private void ShowTechnique()
    {
        Live.IsTableView = false;
        Live.IsPaceView = false;
        Live.IsTechniqueView = true;
    }

    /// <summary>The pace chart: like the strokes page, a look now and then, not remembered for the next workout.</summary>
    [RelayCommand]
    private void ShowPaceChart()
    {
        Live.IsTableView = false;
        Live.IsTechniqueView = false;
        Live.IsPaceView = true;
    }

    private void ChooseLiveView(bool table)
    {
        Live.IsTechniqueView = false;
        Live.IsPaceView = false;
        Live.IsTableView = table;
        _liveViewSettings.Choose(table);
    }

    [RelayCommand(CanExecute = nameof(HasPlan))]
    private Task GoToMachinesAsync() => _navigator.GoToAsync(Routes.Machines);

    [RelayCommand]
    private Task FinishAsync() => _navigator.GoToAsync(Routes.Home);

    [RelayCommand]
    private Task TrainAgainAsync() => _navigator.GoToAsync("../..");

    [RelayCommand]
    private async Task ScanAsync()
    {
        Status = await Machines.SearchAsync(status => Status = status);
    }

    [RelayCommand(CanExecute = nameof(CanStart), IncludeCancelCommand = true)]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        WorkoutPlan plan = Editor.Plan!;
        Dictionary<MachineType, DiscoveredErg> selectedErgs = Machines.Selected();
        LiveSampleBuilder? liveSample = Box.IsJoined ? new LiveSampleBuilder(plan, WorkoutFormat.Segment, Extras.HeartRateMaximum()) : null;
        _liveSample = liveSample;
        Progress<WorkoutProgress> progress = new(update =>
        {
            liveSample?.Show(update, _timeProvider.GetUtcNow());
            ShowProgress(update);
        });
        Progress<ErgConnectionChange> connectionChanges = new(ShowConnectionChange);
        Progress<ErgReadinessChange> readiness = new(change =>
        {
            if (ConnectionNotice == AppResources.WakeMonitorHint)
            {
                ConnectionNotice = string.Empty;
            }

            if (IsRunning && Live.ShowReadiness(change))
            {
                _feedback.MachineReady();
            }
        });
        Progress<ErgLiveSample> liveSamples = new(sample =>
        {
            if (IsRunning)
            {
                StartOnFirstStroke(sample);
                Live.ShowSample(sample);
                liveSample?.Show(sample);
            }
        });
        using CancellationTokenSource clock = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        Summary.Clear();
        _start = new WorkoutStart();
        ManualSteps manual = new() { AskRepetitions = AskRepetitionsAsync };
        _manualSteps = manual;
        // Nothing on a machine marks the start of a segment done off the machines, so it always gets a countdown.
        // In the box's live session the coach gives the start instead.
        int countdown = _startSettings.CountdownSeconds;
        if (plan.OneRound[0].Segment.IsManual)
        {
            countdown = Math.Max(countdown, MinimumCountdownSeconds);
        }

        if (Box.WaitsForCoach)
        {
            countdown = 0;
        }

        Box.BeginRun();

        PaceGuide pace = await new PaceGuides(_history).ForAsync(plan, CancellationToken.None, _powerSettings.Ftps);
        Live.Guides.UsePaceGuide(pace);
        Live.Guides.UseGhost(Extras.Ghost);
        Live.Guides.UseHeartRateMaximum(Extras.HeartRateMaximum());
        Task<bool> strap = Extras.ConnectStrapAsync(cancellationToken);
        Live.Start(plan, countdown);
        Live.WaitsForCoach = Box.WaitsForCoach;
        Live.IsTableView = _liveViewSettings.PrefersTable;
        Live.UseFigures(_liveViewSettings.Figures);
        IsRunning = true;
        _feedback.KeepScreenOn(true);
        _voice?.Reset();
        _keepAlive.Hold();
        if (_stayOnLivePage)
        {
            _stayOnLivePage = false;
        }
        else
        {
            await _navigator.GoToAsync(Routes.Live);
        }

        Task ticking = TickAsync(clock.Token);
        Task broadcasting = liveSample is not null && Box.Joined is CloudLiveState joined
            ? _broadcast.RunAsync(joined.SessionId, () => liveSample.Build(_timeProvider.GetUtcNow(), Live.IsOverRateCap), new Progress<CloudLiveReply>(OnLiveReply), clock.Token)
            : Task.CompletedTask;
        LastResultText = string.Empty;
        ConnectionNotice = plan.UsesMachines ? AppResources.WakeMonitorHint : string.Empty;
        _ = TellIfStrapMissingAsync(strap);
        _reconnectingErgs.Clear();
        Status = plan.UsesMachines ? AppResources.ConnectingMachines : string.Empty;
        LogWorkoutStarting(_logger, plan.Segments.Count);
        foreach ((MachineType machine, DiscoveredErg erg) in selectedErgs)
        {
            LogErgChosen(_logger, machine, erg.SerialNumber);
        }

        string outcome;
        try
        {
            CompletedWorkout workout = await _runWorkout.ExecuteAsync(plan, selectedErgs, new WorkoutObservers(progress, connectionChanges, liveSamples, readiness, manual), cancellationToken, _start, (SharedPlanLink?)Wod ?? Contest, Wod is not null && Scaled, pace);
            outcome = AppResources.WorkoutSaved;
            LogWorkoutSaved(_logger, workout.Results.Count);
            if (liveSample is not null && Box.Joined is CloudLiveState finished)
            {
                // The finish on the box's screen at once, not at the next second (which will not come).
                _ = _boxLive.SendAsync(finished.SessionId, liveSample.Build(_timeProvider.GetUtcNow(), Live.IsOverRateCap), CancellationToken.None);
            }
            Summary.Show(workout, _heartRateSettings.EffectiveMaximum(DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime)));
            Summary.IsPersonalBest = PersonalBests.IsNewBest(workout, await _history.ListAsync(CancellationToken.None));
        }
        catch (WorkoutPreparationException exception)
        {
            foreach (ErgConnectionFailure failure in exception.Failures)
            {
                LogConnectionFailed(_logger, failure.Machine, failure.Erg.SerialNumber, failure.Cause);
            }

            outcome = Localized.Format(AppResources.CouldNotConnect, string.Join(", ", exception.Failures.Select(failure => $"{failure.Machine} {failure.Erg.SerialNumber} ({failure.Cause.Message})")));
        }
        catch (WorkoutInterruptedException exception)
        {
            LogWorkoutInterrupted(_logger, exception);
            string lost = Localized.Format(AppResources.MachineLost, exception.ConnectionLost.Machine, exception.ConnectionLost.SerialNumber);
            outcome = exception.IncompleteWorkout is CompletedWorkout incomplete
                ? Localized.Format(AppResources.SavedIncomplete, lost, incomplete.Results.Count, exception.Plan.Segments.Count)
                : Localized.Format(AppResources.NothingSaved, lost);
            if (exception.IncompleteWorkout is CompletedWorkout done)
            {
                Summary.Show(done, _heartRateSettings.EffectiveMaximum(DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime)));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            outcome = AppResources.WorkoutCancelled;
            LogWorkoutCancelled(_logger);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogWorkoutFailed(_logger, exception);
            outcome = Localized.Format(AppResources.WorkoutFailed, exception.Message);
        }
        finally
        {
            await clock.CancelAsync();
            await ticking;
            await broadcasting;
            _manualSteps = null;
            _liveSample = null;
            IsRunning = false;
            await Extras.DisconnectStrapAsync();
            Live.Clear();
            ConnectionNotice = string.Empty;
            _feedback.KeepScreenOn(false);
            _keepAlive.Release();
        }

        Status = outcome;
        if (_restartForLive)
        {
            // The coach is repeating the start after a false start: the same WOD again, straight away, on this page.
            _restartForLive = false;
            Status = AppResources.LiveBannerRestart;
            _ = StartAgainAsync();
            return;
        }

        if (Summary.HasResult)
        {
            await _navigator.GoToAsync($"../{Routes.Summary}");
        }
        else
        {
            await _navigator.GoToAsync("..");
        }
    }

    private bool HasPlan() => Editor.Plan is not null;

    /// <summary>The big «Done»: the station off the machines that nothing else closes is finished (the snatches, the last run).</summary>
    [RelayCommand]
    private void Done()
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        if (_manualSteps is ManualSteps manual && Live.TryDone(now))
        {
            manual.Done(now);
        }
    }

    /// <summary>The time cap cut a station of repetitions: how many got done counts for the score.</summary>
    private Task<int?> AskRepetitionsAsync(WorkoutSegment segment, CancellationToken cancellationToken)
    {
        int most = segment.Target is RepsTarget target ? target.Repetitions : RepsTarget.Maximum;
        return _dialogs.AskNumberAsync(
            AppResources.RepetitionsAtCapTitle,
            Localized.Format(AppResources.RepetitionsAtCapMessage, WorkoutFormat.Activity(segment), most),
            AppResources.Save,
            AppResources.Skip,
            4);
    }

    private const int MinimumCountdownSeconds = 3;

    [RelayCommand]
    private void BeginCountdown()
    {
        Live.BeginCountdown(_timeProvider.GetUtcNow());
        if (Live.IsCountingDown)
        {
            _feedback.CountdownStep();
        }
    }

    /// <summary>The athlete set off on the first machine before (or instead of) the countdown: the clock starts with that first stroke.</summary>
    private void StartOnFirstStroke(ErgLiveSample live)
    {
        if (_start is not { HasStarted: false }
            || Live.CurrentMachine != live.Machine
            || Editor.Plan?.OneRound[0].Segment.Machine != live.Machine
            || (live.Sample.ElapsedTime <= TimeSpan.Zero && live.Sample.Distance.Meters <= 0))
        {
            return;
        }

        StartClock(_timeProvider.GetUtcNow() - live.Sample.ElapsedTime);
    }

    private void StartClock(DateTimeOffset? at)
    {
        if (at is DateTimeOffset startedAt && _start is not null && _start.Go(startedAt))
        {
            Live.StartClock(startedAt);
            _liveSample?.Started(startedAt);
            LogClockStarted(_logger, startedAt);
        }
    }

    private async Task TickAsync(CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(250), _timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                LiveTick tick = Live.Tick(_timeProvider.GetUtcNow());
                if (tick.HasFlag(LiveTick.CountdownStep))
                {
                    _feedback.CountdownStep();
                }

                if (tick.HasFlag(LiveTick.CountdownFinished))
                {
                    StartClock(Live.ClockStartedAt);
                    _feedback.Go();
                }

                if (tick.HasFlag(LiveTick.RestEnded))
                {
                    _feedback.MachineReady();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>What the box's live session answered: ready, the coach's countdown, or a start to do again.</summary>
    private void OnLiveReply(CloudLiveReply reply)
    {
        if (!IsRunning)
        {
            return;
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        BoxLiveStep step = Box.Show(reply, now, _liveSample?.HasStarted == true, Live.CanPressStart);
        if (step.SendReady is bool ready && Box.Joined is CloudLiveState joined)
        {
            _ = _boxLive.ReadyAsync(joined.SessionId, ready, CancellationToken.None);
        }

        if (step.CancelCountdown)
        {
            Live.CancelCountdown();
        }

        if (step.CountdownTo is DateTimeOffset go)
        {
            Live.CountDownTo(go, Editor.Plan?.OneRound[0].Segment.IsManual == true, now);
            if (Live.IsCountingDown)
            {
                _feedback.CountdownStep();
            }
        }

        if (step.Restart && !_restartForLive)
        {
            _restartForLive = true;
            StartCancelCommand.Execute(null);
        }
    }

    /// <summary>Starts the same WOD again once the cancelled run has ended; if it cannot, back to the machines.</summary>
    private async Task StartAgainAsync()
    {
        for (int tries = 0; tries < 50 && StartCommand.IsRunning; tries++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), _timeProvider);
        }

        if (StartCommand.CanExecute(null))
        {
            _stayOnLivePage = true;
            StartCommand.Execute(null);
        }
        else
        {
            await _navigator.GoToAsync("..");
        }
    }

    private bool CanStart()
    {
        return !IsRunning && Editor.Plan is not null && Machines.IsComplete;
    }

    private void OnPlanChanged(object? sender, EventArgs args)
    {
        Machines.For(Editor.Plan?.RequiredMachines ?? []);
        OnPropertyChanged(nameof(NeedsMachines));
        OnPropertyChanged(nameof(IsWithoutMachines));
        GoToMachinesCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        StartCommand.NotifyCanExecuteChanged();
    }

    private void ShowProgress(WorkoutProgress progress)
    {
        if (!IsRunning)
        {
            return;
        }

        Live.ShowProgress(progress, _timeProvider.GetUtcNow());
        _voice?.Follow(progress, _timeProvider.GetUtcNow());
        if (progress.IsFinished)
        {
            // The very end, right when it happens, not after saving: the athlete may still be going flat out.
            _feedback.WorkoutEnded();
        }
        else
        {
            _feedback.SegmentStarted();
        }

        Status = progress.IsFinished ? AppResources.Saving : AppResources.Training;
        LastResultText = progress.LastResult is SegmentResult result ? Localized.Format(AppResources.LastResult, WorkoutFormat.Result(result)) : string.Empty;
    }

    private void ShowConnectionChange(ErgConnectionChange change)
    {
        string erg = $"{change.Machine} {change.SerialNumber}";
        if (change.State == ErgConnectionState.Reconnecting)
        {
            _reconnectingErgs.Add(erg);
        }
        else
        {
            _reconnectingErgs.Remove(erg);
        }

        ConnectionNotice = _reconnectingErgs.Count > 0
            ? Localized.Format(AppResources.Reconnecting, string.Join(", ", _reconnectingErgs))
            : change.State == ErgConnectionState.Connected ? Localized.Format(AppResources.Reconnected, erg) : string.Empty;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The workout could not be saved.")]
    private static partial void LogSaveFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Clock started at {StartedAt:O}.")]
    private static partial void LogClockStarted(ILogger logger, DateTimeOffset startedAt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting a workout of {SegmentCount} segments.")]
    private static partial void LogWorkoutStarting(ILogger logger, int segmentCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Machine} on PM5 {SerialNumber}.")]
    private static partial void LogErgChosen(ILogger logger, MachineType machine, string serialNumber);

    [LoggerMessage(Level = LogLevel.Information, Message = "Workout saved with {ResultCount} results.")]
    private static partial void LogWorkoutSaved(ILogger logger, int resultCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not connect {Machine} {SerialNumber}.")]
    private static partial void LogConnectionFailed(ILogger logger, MachineType machine, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The workout was interrupted.")]
    private static partial void LogWorkoutInterrupted(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The workout was cancelled.")]
    private static partial void LogWorkoutCancelled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "The workout failed.")]
    private static partial void LogWorkoutFailed(ILogger logger, Exception exception);
}
