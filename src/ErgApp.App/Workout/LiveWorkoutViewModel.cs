using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Ergs;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

public sealed partial class LiveWorkoutViewModel : ObservableObject
{
    private const string NoFigure = "--";

    private readonly Dictionary<MachineType, ErgReadiness> _readiness = [];
    private WorkoutPlan? _plan;
    private PlannedSegment? _current;
    private DateTimeOffset? _clockStartedAt;
    private bool _hasMovedThisSegment;
    private DateTimeOffset? _restEndsAt;
    private int _countdownSeconds;
    private DateTimeOffset? _countdownEndsAt;
    private int _countdownLeft;
    private bool _countdownStartsClock = true;
    private DateTimeOffset? _noteShownUntil;
    private PlannedSegment? _notedSegment;
    private bool _noteWaitsForStart;
    private static readonly TimeSpan s_noteTime = TimeSpan.FromSeconds(10);
    private readonly StrokeTechniqueTally _segmentStrokes = new();
    private ForceCurve? _lastCurve;
    private readonly PaceTrace _paceTrace = new();

    public LiveWorkoutViewModel()
    {
        Clear();
        UseFigures(LiveFigures.All);
    }

    /// <summary>Every segment of the workout (one round of an AMRAP), for the table view.</summary>
    public LiveTableViewModel Table { get; } = new();

    /// <summary>What the athlete is measured against in each machine segment: target pace, cadence, heart rate zone and ghost.</summary>
    public LiveGuidesViewModel Guides { get; } = new();

    /// <summary>The athlete chose to see the whole workout as a table instead of the big figures of one segment.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardView))]
    public partial bool IsTableView { get; set; }

    /// <summary>The athlete chose to look at their strokes: the last pull over the segment's average, and its rhythm.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardView))]
    public partial bool IsTechniqueView { get; set; }

    /// <summary>The athlete chose to see their pace drawn second by second, against the average and the target.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardView))]
    public partial bool IsPaceView { get; set; }

    public bool IsCardView => !IsTableView && !IsTechniqueView && !IsPaceView;

    /// <summary>The cards of the card view: the figures the athlete chose, in their order (all of them, as always, by default).</summary>
    public ObservableCollection<LiveFigureTileViewModel> Tiles { get; } = [];

    public void UseFigures(IReadOnlyList<LiveFigure> figures)
    {
        ArgumentNullException.ThrowIfNull(figures);
        if (Tiles.Select(tile => tile.Figure).SequenceEqual(figures))
        {
            return;
        }

        Tiles.Clear();
        for (int index = 0; index < figures.Count; index++)
        {
            Tiles.Add(new LiveFigureTileViewModel(this, figures[index], isLarge: index < 2));
        }

        ArrangeRows();
    }

    /// <summary>The cards shown, two to a row: those with nothing to show yet (stroke data) leave no hole.</summary>
    public ObservableCollection<LiveFigureRowViewModel> TileRows { get; } = [];

    private void ArrangeRows()
    {
        List<LiveFigureTileViewModel> shown = [.. Tiles.Where(tile => tile.IsShown)];
        TileRows.Clear();
        for (int index = 0; index < shown.Count; index += 2)
        {
            TileRows.Add(new LiveFigureRowViewModel(shown[index], index + 1 < shown.Count ? shown[index + 1] : null));
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        foreach (LiveFigureTileViewModel tile in Tiles)
        {
            tile.Changed(e?.PropertyName);
        }

        if (e?.PropertyName == nameof(HasStroke))
        {
            ArrangeRows();
        }
    }

    /// <summary>The segment's pace so far, as a line.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPaceChart))]
    public partial PaceTraceDrawing PaceChart { get; private set; }

    public bool HasPaceChart => !PaceChart.IsEmpty;

    [ObservableProperty]
    public partial string TotalTime { get; private set; }

    [ObservableProperty]
    public partial string Counter { get; private set; }

    [ObservableProperty]
    public partial string CurrentActivity { get; private set; }

    [ObservableProperty]
    public partial string CurrentTarget { get; private set; }

    [ObservableProperty]
    public partial string NextSegment { get; private set; }

    [ObservableProperty]
    public partial string PaceLabel { get; private set; }

    [ObservableProperty]
    public partial string Pace { get; private set; }

    [ObservableProperty]
    public partial string CurrentPaceLabel { get; private set; }

    [ObservableProperty]
    public partial string CurrentPace { get; private set; }

    [ObservableProperty]
    public partial string RemainingLabel { get; private set; }

    [ObservableProperty]
    public partial string Remaining { get; private set; }

    [ObservableProperty]
    public partial string Calories { get; private set; }

    [ObservableProperty]
    public partial string StrokeRateLabel { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReadiness))]
    public partial string ReadinessText { get; private set; }

    [ObservableProperty]
    public partial bool IsWaitingForMachine { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsDone))]
    public partial bool IsFinished { get; private set; }

    [ObservableProperty]
    public partial bool IsMachineReady { get; private set; }

    [ObservableProperty]
    public partial bool MustStopMachine { get; private set; }

    /// <summary>The rest after the last segment is running: a countdown, and no «go» until it ends.</summary>
    [ObservableProperty]
    public partial bool IsResting { get; private set; }

    [ObservableProperty]
    public partial string RestText { get; private set; }

    /// <summary>The machines are set up for the first segment and the clock has not started yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsStartButton), nameof(HasStartHint), nameof(ShowsDone))]
    public partial bool IsWaitingToStart { get; private set; }

    /// <summary>The cadence right now is above the segment's cap: kept up, the result stays out of the ranking.</summary>
    [ObservableProperty]
    public partial bool IsOverRateCap { get; private set; }

    [ObservableProperty]
    public partial string RateCapText { get; private set; }

    /// <summary>The station the athlete is on is off the machines and nothing after it ends it: they say when it is done.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsDone))]
    public partial bool EndsByHand { get; private set; }

    /// <summary>The big «Done» button: a station closed by hand, with the clock running.</summary>
    public bool ShowsDone => EndsByHand && !IsWaitingToStart && !IsFinished;

    private static readonly TimeSpan s_doneGuard = TimeSpan.FromSeconds(1.5);
    private DateTimeOffset _lastDoneAt = DateTimeOffset.MinValue;

    /// <summary>
    /// The athlete says the station is done; false for a second tap straight after the first (a sweaty double tap must
    /// not close the next station too) or when there is nothing to close.
    /// </summary>
    public bool TryDone(DateTimeOffset now)
    {
        if (!ShowsDone || now - _lastDoneAt < s_doneGuard)
        {
            return false;
        }

        _lastDoneAt = now;
        return true;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsStartButton))]
    public partial bool IsCountingDown { get; private set; }

    [ObservableProperty]
    public partial string CountdownText { get; private set; }

    /// <summary>Start can be pressed once the first machine is ready, or straight away when the workout opens off the machines.</summary>
    [ObservableProperty]
    public partial bool CanPressStart { get; private set; }

    public bool UsesCountdown => _countdownSeconds > 0;

    public bool ShowsStartButton => IsWaitingToStart && UsesCountdown && !IsCountingDown && !WaitsForCoach;

    public bool HasStartHint => IsWaitingToStart && !UsesCountdown && !WaitsForCoach;

    /// <summary>In the box's live session the coach gives the start: no button and no hint, their countdown instead.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsStartButton), nameof(HasStartHint))]
    public partial bool WaitsForCoach { get; set; }

    public bool HasReadiness => ReadinessText.Length > 0;

    public MachineType? CurrentMachine => _current?.Segment.Machine;

    [ObservableProperty]
    public partial string SegmentTime { get; private set; }

    [ObservableProperty]
    public partial string Meters { get; private set; }

    [ObservableProperty]
    public partial string Watts { get; private set; }

    [ObservableProperty]
    public partial string StrokeRate { get; private set; }

    [ObservableProperty]
    public partial string HeartRate { get; private set; }

    [ObservableProperty]
    public partial string StrokeCount { get; private set; }

    /// <summary>How long the last drive was, when the monitor sends its stroke data (rower and ski).</summary>
    [ObservableProperty]
    public partial string StrokeLength { get; private set; }

    /// <summary>How hard the last drive pulled, on average and at its peak, in kilos of force.</summary>
    [ObservableProperty]
    public partial string StrokeForce { get; private set; }

    [ObservableProperty]
    public partial bool HasStroke { get; private set; }

    /// <summary>How long the last drive and recovery took, and their rhythm (1:2 means twice as long coming back).</summary>
    [ObservableProperty]
    public partial string StrokeRhythm { get; private set; }

    /// <summary>The last stroke's pull over the segment's average, when the monitor sends its force curve.</summary>
    [ObservableProperty]
    public partial ForceCurveDrawing StrokeCurve { get; private set; }

    [ObservableProperty]
    public partial bool HasStrokeCurve { get; private set; }

    /// <summary>The coach's note for the segment just started; it goes away by itself after 10 seconds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    public partial string NoteText { get; private set; }

    public bool HasNote => NoteText.Length > 0;

    /// <summary>How much of the workout is done, from 0 to 1: segments done, or the clock for an AMRAP.</summary>
    [ObservableProperty]
    public partial double WorkoutProgress { get; private set; }

    [ObservableProperty]
    public partial string DragFactor { get; private set; }

    [ObservableProperty]
    public partial string ProjectionLabel { get; private set; }

    [ObservableProperty]
    public partial string Projection { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsManual))]
    public partial bool IsOnMachine { get; private set; }

    public bool IsManual => !IsOnMachine && _current is not null;

    public void Start(WorkoutPlan plan, int countdownSeconds = 0)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentOutOfRangeException.ThrowIfNegative(countdownSeconds);
        _plan = plan;
        _clockStartedAt = null;
        _countdownSeconds = countdownSeconds;
        OnPropertyChanged(nameof(UsesCountdown));
        Table.Start(plan);
        ShowSegment(plan.SegmentAt(1));
        Table.Show(progress: null, _current);
        Counter = AppResources.ConnectingMachines;
        TotalTime = WorkoutFormat.Time(TimeSpan.Zero);
    }

    public void ShowProgress(WorkoutProgress progress, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(progress);
        IsWaitingToStart = _clockStartedAt is null && !progress.IsFinished;
        _restEndsAt = progress.IsRestingAt(now) ? progress.RestEndsAt : null;
        if (progress.TotalSegments is int total && total > 0)
        {
            WorkoutProgress = Math.Clamp((double)progress.CompletedSegments / total, 0, 1);
        }

        ShowSegment(progress.Next);
        Table.Show(progress, _current);
        ShowNote(progress.Next, now);
        ShowRest(now);
    }

    public void ShowSample(ErgLiveSample live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (_current?.Segment.Machine is not MachineType machine || machine != live.Machine)
        {
            return;
        }

        ErgSample sample = live.Sample;
        Distance reference = machine.PaceReferenceDistance();
        Pace = WorkoutFormat.PaceTime(Domain.Measures.Pace.Calculate(sample.Distance, sample.ElapsedTime, reference));
        CurrentPace = sample.CurrentSpeedMetersPerSecond is double speed ? WorkoutFormat.Time(TimeSpan.FromSeconds(reference.Meters / speed)) : NoFigure;
        SegmentTime = WorkoutFormat.Time(sample.ElapsedTime);
        Meters = sample.Distance.Meters.ToString("N0", CultureInfo.CurrentCulture);
        Remaining = RemainingOf(_current!.Segment.Target, sample);
        Calories = sample.Calories?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        Watts = sample.Watts.ToString(CultureInfo.CurrentCulture);
        StrokeRate = sample.StrokeRate.ToString(CultureInfo.CurrentCulture);
        IsOverRateCap = _current!.Segment.IsBrokenBy(sample.StrokeRate);
        Guides.Show(sample, reference);
        HeartRate = sample.HeartRate?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        StrokeCount = sample.StrokeCount?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        DragFactor = sample.DragFactor?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        ShowStroke(sample.Stroke);
        ShowCurve(sample);
        ShowPaceChart(sample, reference);
        Projection = _current!.Segment.Target switch
        {
            DistanceTarget when sample.ProjectedTime is TimeSpan projectedTime => WorkoutFormat.Clock(projectedTime),
            TimeTarget when sample.ProjectedDistanceMeters is int projectedMeters => projectedMeters.ToString("N0", CultureInfo.CurrentCulture),
            _ => NoFigure,
        };
        Table.ShowLive(_current!, sample);
        if (!_hasMovedThisSegment && (sample.ElapsedTime > TimeSpan.Zero || sample.Distance.Meters > 0))
        {
            _hasMovedThisSegment = true;
            ShowReadiness();
        }
    }

    /// <summary>The drive length and force of the last stroke; the cards appear the first time the monitor sends them.</summary>
    private void ShowStroke(StrokeMetrics? stroke)
    {
        if (stroke is null)
        {
            return;
        }

        HasStroke = true;
        StrokeRhythm = stroke.DriveTime > TimeSpan.Zero && stroke.RecoveryTime > TimeSpan.Zero
            ? Localized.Format(
                AppResources.StrokeRhythmValue,
                stroke.DriveTime.TotalSeconds.ToString("0.00", CultureInfo.CurrentCulture),
                stroke.RecoveryTime.TotalSeconds.ToString("0.00", CultureInfo.CurrentCulture),
                (stroke.RecoveryTime / stroke.DriveTime).ToString("0.0", CultureInfo.CurrentCulture))
            : NoFigure;
        StrokeLength = stroke.DriveLengthMeters > 0 ? Localized.Format(AppResources.StrokeLengthValue, stroke.DriveLengthMeters.ToString("0.00", CultureInfo.CurrentCulture)) : NoFigure;
        StrokeForce = stroke.AverageForceNewtons > 0
            ? Localized.Format(AppResources.StrokeForceValue, Math.Round(stroke.AverageForceKilos).ToString(CultureInfo.CurrentCulture), Math.Round(stroke.PeakForceKilos).ToString(CultureInfo.CurrentCulture))
            : NoFigure;
    }

    /// <summary>A new second of the segment on the pace chart, with the average and the target band behind it.</summary>
    private void ShowPaceChart(ErgSample sample, Distance reference)
    {
        if (sample.CurrentSpeedMetersPerSecond is not double speed || speed <= 0
            || !_paceTrace.Add(sample.ElapsedTime, TimeSpan.FromSeconds(reference.Meters / speed)))
        {
            return;
        }

        TimeSpan? average = Domain.Measures.Pace.Calculate(sample.Distance, sample.ElapsedTime, reference)?.Time;
        PaceChart = new PaceTraceDrawing([.. _paceTrace.Points], average, Guides.Band);
    }

    /// <summary>A new pull: drawn over the average of the segment's pulls so far.</summary>
    private void ShowCurve(ErgSample sample)
    {
        _segmentStrokes.Observe(sample.Stroke, sample.ForceCurve);
        if (sample.ForceCurve is not ForceCurve curve || ReferenceEquals(curve, _lastCurve))
        {
            return;
        }

        _lastCurve = curve;
        StrokeCurve = new ForceCurveDrawing(curve.Resampled(StrokeTechnique.CurvePoints), _segmentStrokes.Result()?.ForceCurve);
        HasStrokeCurve = true;
    }

    /// <summary>Takes a machine's readiness; returns true when the machine the athlete is on has just become ready.</summary>
    public bool ShowReadiness(ErgReadinessChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        _readiness.TryGetValue(change.Machine, out ErgReadiness before);
        _readiness[change.Machine] = change.Readiness;
        if (change.Readiness != ErgReadiness.Ready)
        {
            _hasMovedThisSegment = change.Machine == CurrentMachine ? false : _hasMovedThisSegment;
        }

        ShowReadiness();
        return !IsResting && change.Machine == CurrentMachine && change.Readiness == ErgReadiness.Ready && before != ErgReadiness.Ready;
    }

    private void ShowReadiness()
    {
        ErgReadiness readiness = CurrentMachine is MachineType machine && _readiness.TryGetValue(machine, out ErgReadiness known) ? known : ErgReadiness.Idle;
        string machineName = CurrentMachine?.ToString() ?? string.Empty;
        bool startsWithCountdown = IsWaitingToStart && UsesCountdown;
        CanPressStart = IsWaitingToStart && (readiness == ErgReadiness.Ready || _current?.Segment.IsManual == true);
        IsWaitingForMachine = readiness == ErgReadiness.Preparing && !IsResting;
        IsMachineReady = readiness == ErgReadiness.Ready && !_hasMovedThisSegment && !IsResting && !startsWithCountdown;
        MustStopMachine = readiness is ErgReadiness.StopToReprogram or ErgReadiness.FinishOnMonitor;
        ReadinessText = readiness switch
        {
            ErgReadiness.Preparing => Localized.Format(AppResources.ReadyWait, machineName),
            ErgReadiness.Ready when !_hasMovedThisSegment => Localized.Format(AppResources.ReadyGo, machineName),
            ErgReadiness.StopToReprogram => Localized.Format(AppResources.ReadyStop, machineName),
            ErgReadiness.FinishOnMonitor => Localized.Format(AppResources.ReadyFinishOnMonitor, machineName),
            _ => string.Empty,
        };
    }

    private static string RemainingOf(SegmentTarget target, ErgSample sample)
    {
        return target switch
        {
            DistanceTarget distance => Math.Max(0, distance.Distance.Meters - sample.Distance.Meters).ToString("N0", CultureInfo.CurrentCulture),
            TimeTarget time => WorkoutFormat.Time(time.Duration > sample.ElapsedTime ? time.Duration - sample.ElapsedTime : TimeSpan.Zero),
            CaloriesTarget calories when sample.Calories is int done => Math.Max(0, calories.Calories - done).ToString(CultureInfo.CurrentCulture),
            _ => NoFigure,
        };
    }

    public void BeginCountdown(DateTimeOffset now)
    {
        if (!ShowsStartButton || !CanPressStart)
        {
            return;
        }

        _countdownEndsAt = now + TimeSpan.FromSeconds(_countdownSeconds);
        _countdownLeft = _countdownSeconds;
        CountdownText = _countdownSeconds.ToString(CultureInfo.CurrentCulture);
        IsCountingDown = true;
    }

    /// <summary>
    /// The coach's countdown, on the phone's clock: the same big numbers as the athlete's own. The clock starts with
    /// it only when the workout begins off the machines; on a machine it starts with the first stroke, as on the PM5.
    /// </summary>
    public void CountDownTo(DateTimeOffset end, bool startsClock, DateTimeOffset now)
    {
        if (_clockStartedAt is not null || end <= now)
        {
            return;
        }

        _countdownEndsAt = end;
        _countdownStartsClock = startsClock;
        _countdownLeft = (int)Math.Ceiling((end - now).TotalSeconds);
        CountdownText = _countdownLeft.ToString(CultureInfo.CurrentCulture);
        IsCountingDown = true;
    }

    /// <summary>The coach prepared the start again: the countdown that was running stops.</summary>
    public void CancelCountdown()
    {
        if (_clockStartedAt is not null)
        {
            return;
        }

        _countdownEndsAt = null;
        _countdownStartsClock = true;
        IsCountingDown = false;
        CountdownText = string.Empty;
    }

    /// <summary>The workout clock starts now: the countdown ended or the athlete set off.</summary>
    public void StartClock(DateTimeOffset at)
    {
        if (_clockStartedAt is not null)
        {
            return;
        }

        _clockStartedAt = at;
        _countdownEndsAt = null;
        if (_noteWaitsForStart)
        {
            _noteWaitsForStart = false;
            _noteShownUntil = at + s_noteTime;
        }

        IsCountingDown = false;
        IsWaitingToStart = false;
        ShowReadiness();
    }

    /// <summary>Moves the clocks on and says what that brought: a rest that ended, a countdown second, the end of the countdown.</summary>
    public LiveTick Tick(DateTimeOffset now)
    {
        if (_plan is not null && _clockStartedAt is DateTimeOffset startedAt && now >= startedAt)
        {
            TotalTime = WorkoutFormat.Time(now - startedAt);
        }

        LiveTick tick = LiveTick.None;
        if (_countdownEndsAt is DateTimeOffset countdownEndsAt)
        {
            int left = (int)Math.Ceiling((countdownEndsAt - now).TotalSeconds);
            if (left <= 0 && _countdownStartsClock)
            {
                StartClock(countdownEndsAt);
                tick |= LiveTick.CountdownFinished;
            }
            else if (left <= 0)
            {
                _countdownEndsAt = null;
                _countdownStartsClock = true;
                IsCountingDown = false;
                tick |= LiveTick.CountdownFinished;
            }
            else if (left != _countdownLeft)
            {
                _countdownLeft = left;
                CountdownText = left.ToString(CultureInfo.CurrentCulture);
                tick |= LiveTick.CountdownStep;
            }
        }

        if (_plan?.Scoring is AmrapScoring amrap && _clockStartedAt is DateTimeOffset amrapStart)
        {
            WorkoutProgress = Math.Clamp((now - amrapStart) / amrap.Duration, 0, 1);
        }

        if (_noteShownUntil is DateTimeOffset until && now >= until)
        {
            _noteShownUntil = null;
            NoteText = string.Empty;
        }

        bool wasResting = IsResting;
        ShowRest(now);
        return wasResting && !IsResting ? tick | LiveTick.RestEnded : tick;
    }

    public DateTimeOffset? ClockStartedAt => _clockStartedAt;

    /// <summary>The note shows when the segment starts: right away, or once the clock starts for the first one.</summary>
    private void ShowNote(PlannedSegment? segment, DateTimeOffset now)
    {
        if (segment is null || ReferenceEquals(segment, _notedSegment))
        {
            return;
        }

        _notedSegment = segment;
        NoteText = segment.Segment.Notes ?? string.Empty;
        _noteWaitsForStart = HasNote && _clockStartedAt is null;
        _noteShownUntil = HasNote && !_noteWaitsForStart ? now + s_noteTime : null;
    }

    private void ShowRest(DateTimeOffset now)
    {
        bool isResting = _restEndsAt is DateTimeOffset restEndsAt && now < restEndsAt;
        RestText = isResting ? Localized.Format(AppResources.Resting, WorkoutFormat.Clock(_restEndsAt!.Value - now)) : string.Empty;
        if (isResting == IsResting)
        {
            return;
        }

        IsResting = isResting;
        if (!isResting)
        {
            _restEndsAt = null;
        }

        ShowReadiness();
    }

    public void Clear()
    {
        _plan = null;
        Table.Clear();
        _current = null;
        _clockStartedAt = null;
        _readiness.Clear();
        _hasMovedThisSegment = false;
        _restEndsAt = null;
        IsResting = false;
        RestText = string.Empty;
        _countdownEndsAt = null;
        _countdownStartsClock = true;
        IsCountingDown = false;
        IsWaitingToStart = false;
        WaitsForCoach = false;
        EndsByHand = false;
        IsOverRateCap = false;
        RateCapText = string.Empty;
        _lastDoneAt = DateTimeOffset.MinValue;
        CanPressStart = false;
        _noteShownUntil = null;
        _noteWaitsForStart = false;
        _notedSegment = null;
        NoteText = string.Empty;
        WorkoutProgress = 0;
        CountdownText = string.Empty;
        IsFinished = false;
        ReadinessText = string.Empty;
        IsWaitingForMachine = false;
        IsMachineReady = false;
        MustStopMachine = false;
        CurrentPaceLabel = string.Empty;
        RemainingLabel = string.Empty;
        StrokeRateLabel = AppResources.StrokeRate;
        ProjectionLabel = AppResources.ProjectedTime;
        TotalTime = WorkoutFormat.Time(TimeSpan.Zero);
        Counter = string.Empty;
        CurrentActivity = string.Empty;
        CurrentTarget = string.Empty;
        NextSegment = string.Empty;
        PaceLabel = string.Empty;
        Guides.Begin(null);
        ResetFigures();
    }

    private void ShowSegment(PlannedSegment? current)
    {
        // On the same machine, already going, the monitor moves on to the next segment by itself: no «go» to show.
        bool goesOnWithoutStopping = _current?.Segment.Machine is MachineType previous
            && current?.Segment.Machine == previous
            && _readiness.TryGetValue(previous, out ErgReadiness readiness)
            && readiness == ErgReadiness.Ready;
        _current = current;
        _hasMovedThisSegment = goesOnWithoutStopping;
        ResetFigures();
        ShowReadiness();
        IsFinished = _plan is not null && current is null;
        EndsByHand = _plan is not null && current is not null && _plan.EndsByHand(current.Position);
        OnPropertyChanged(nameof(ShowsDone));
        if (_plan is null || current is null)
        {
            Counter = AppResources.Saving;
            CurrentActivity = string.Empty;
            CurrentTarget = string.Empty;
            NextSegment = string.Empty;
            IsOnMachine = false;
            Guides.Begin(null);
            return;
        }

        Counter = _plan.IsAmrap
            ? Localized.Format(AppResources.CounterAmrap, current.Round, current.Position - ((current.Round - 1) * _plan.OneRound.Count), _plan.OneRound.Count)
            : Localized.Format(AppResources.CounterForTime, current.Position, _plan.OneRound.Count);
        CurrentActivity = WorkoutFormat.Activity(current.Segment);
        CurrentTarget = WorkoutFormat.Target(current.Segment);
        IsOnMachine = current.Segment.Machine is not null;
        PaceLabel = current.Segment.Machine is MachineType machine ? Localized.Format(AppResources.AveragePace, machine.PaceReferenceDistance().Meters)
            : EndsByHand ? AppResources.ByHandSegmentHint
            : AppResources.ManualSegmentHint;
        CurrentPaceLabel = current.Segment.Machine is MachineType onMachine ? Localized.Format(AppResources.CurrentPace, onMachine.PaceReferenceDistance().Meters) : string.Empty;
        string rateLabel = current.Segment.Machine == MachineType.BikeErg ? AppResources.Cadence : AppResources.StrokeRate;
        StrokeRateLabel = current.Segment.TargetStrokeRate is int targetRate ? Localized.Format(AppResources.RateWithTarget, rateLabel, targetRate) : rateLabel;
        RateCapText = current.Segment.StrokeRateCap is int cap ? Localized.Format(AppResources.RateCapOver, cap) : string.Empty;
        IsOverRateCap = false;
        Guides.Begin(current);
        ProjectionLabel = current.Segment.Target is TimeTarget ? AppResources.ProjectedMeters : AppResources.ProjectedTime;
        RemainingLabel = current.Segment.Target switch
        {
            TimeTarget => AppResources.TimeLeft,
            CaloriesTarget => AppResources.CaloriesLeft,
            _ => AppResources.MetersLeft,
        };
        NextSegment = _plan.SegmentAt(current.Position + 1) is PlannedSegment next ? Localized.Format(AppResources.NextSegment, WorkoutFormat.Segment(next.Segment)) : AppResources.LastSegment;
    }

    private void ResetFigures()
    {
        Pace = NoFigure;
        CurrentPace = NoFigure;
        Remaining = NoFigure;
        Calories = NoFigure;
        SegmentTime = NoFigure;
        Meters = NoFigure;
        Watts = NoFigure;
        StrokeRate = NoFigure;
        HeartRate = NoFigure;
        StrokeCount = NoFigure;
        StrokeLength = NoFigure;
        StrokeForce = NoFigure;
        HasStroke = false;
        StrokeRhythm = NoFigure;
        StrokeCurve = new ForceCurveDrawing([]);
        HasStrokeCurve = false;
        _segmentStrokes.Reset();
        _lastCurve = null;
        _paceTrace.Reset();
        PaceChart = new PaceTraceDrawing([]);
        DragFactor = NoFigure;
        Projection = NoFigure;
    }
}
