using System.Collections.ObjectModel;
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
    private DateTimeOffset? _noteShownUntil;
    private PlannedSegment? _notedSegment;
    private bool _noteWaitsForStart;
    private int _finishedPosition;
    private int _shownRound;
    private static readonly TimeSpan s_noteTime = TimeSpan.FromSeconds(10);
    private PaceGuide _paceGuide = PaceGuide.None;
    private PaceWatch? _paceWatch;
    private RateWatch? _rateWatch;
    private GhostRun? _ghost;
    private int? _maximumHeartRate;

    public LiveWorkoutViewModel()
    {
        Clear();
    }

    /// <summary>Every segment of the workout (one round of an AMRAP), for the table view.</summary>
    public ObservableCollection<LiveRowViewModel> Rows { get; } = [];

    /// <summary>The athlete chose to see the whole workout as a table instead of the big figures of one segment.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardView))]
    public partial bool IsTableView { get; set; }

    public bool IsCardView => !IsTableView;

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

    /// <summary>The segment has a target pace worked out for the athlete: shown beside the pace, in colour.</summary>
    [ObservableProperty]
    public partial bool HasPaceTarget { get; private set; }

    [ObservableProperty]
    public partial string PaceTargetText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnPace), nameof(IsSlow), nameof(IsFast))]
    public partial PaceVerdict? PaceState { get; private set; }

    public bool IsOnPace => PaceState is null or PaceVerdict.OnPace;

    public bool IsSlow => PaceState == PaceVerdict.Slow;

    public bool IsFast => PaceState == PaceVerdict.Fast;

    /// <summary>The segment asks for the 2000 m pace and there is no 2000 m on that machine yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPaceHint))]
    public partial string PaceHint { get; private set; } = string.Empty;

    public bool HasPaceHint => PaceHint.Length > 0;

    /// <summary>The athlete has been off the target pace or cadence for a few seconds: a buzz tells them without looking.</summary>
    public event EventHandler? OffTarget;

    /// <summary>The cadence is more than two strokes off the segment's target.</summary>
    [ObservableProperty]
    public partial bool IsRateOff { get; private set; }

    /// <summary>The zone of the heart rate now against the athlete's maximum («Z4 · 86 %»); empty without both.</summary>
    [ObservableProperty]
    public partial string HeartRateZoneText { get; private set; } = string.Empty;

    /// <summary>An earlier run of this workout raced live, in this segment.</summary>
    [ObservableProperty]
    public partial bool HasGhost { get; private set; }

    /// <summary>Metres ahead of the earlier run (+) or behind it (−).</summary>
    [ObservableProperty]
    public partial string GhostText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsAheadOfGhost { get; private set; }

    [ObservableProperty]
    public partial bool IsBehindGhost { get; private set; }

    /// <summary>The earlier run to race against in this workout, if the athlete chose one.</summary>
    public void UseGhost(GhostRun? ghost) => _ghost = ghost;

    /// <summary>The athlete's maximum heart rate, for the zones; none hides them.</summary>
    public void UseHeartRateMaximum(int? maximum) => _maximumHeartRate = maximum;

    /// <summary>The target paces of the workout about to start, worked out for this athlete.</summary>
    public void UsePaceGuide(PaceGuide guide)
    {
        ArgumentNullException.ThrowIfNull(guide);
        _paceGuide = guide;
    }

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

    public bool ShowsStartButton => IsWaitingToStart && UsesCountdown && !IsCountingDown;

    public bool HasStartHint => IsWaitingToStart && !UsesCountdown;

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
        Rows.Clear();
        _finishedPosition = 0;
        _shownRound = 0;
        foreach (PlannedSegment planned in plan.OneRound)
        {
            Rows.Add(new LiveRowViewModel(planned.Position, planned.Segment));
        }

        ShowSegment(plan.SegmentAt(1));
        ShowRows(progress: null);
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
        ShowRows(progress);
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
        WatchPace(sample, reference);
        WatchRate(sample);
        ShowZone(sample.HeartRate);
        ShowGhost(sample);
        HeartRate = sample.HeartRate?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        StrokeCount = sample.StrokeCount?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        DragFactor = sample.DragFactor?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        ShowStroke(sample.Stroke);
        Projection = _current!.Segment.Target switch
        {
            DistanceTarget when sample.ProjectedTime is TimeSpan projectedTime => WorkoutFormat.Clock(projectedTime),
            TimeTarget when sample.ProjectedDistanceMeters is int projectedMeters => projectedMeters.ToString("N0", CultureInfo.CurrentCulture),
            _ => NoFigure,
        };
        RowOf(_current!)?.ShowLive(sample);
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
        StrokeLength = stroke.DriveLengthMeters > 0 ? string.Format(CultureInfo.CurrentCulture, AppResources.StrokeLengthValue, stroke.DriveLengthMeters.ToString("0.00", CultureInfo.CurrentCulture)) : NoFigure;
        StrokeForce = stroke.AverageForceNewtons > 0
            ? string.Format(CultureInfo.CurrentCulture, AppResources.StrokeForceValue, Math.Round(stroke.AverageForceKilos).ToString(CultureInfo.CurrentCulture), Math.Round(stroke.PeakForceKilos).ToString(CultureInfo.CurrentCulture))
            : NoFigure;
    }

    /// <summary>The pace right now (or the average until the monitor gives one) against the target, once the athlete is moving.</summary>
    private void WatchPace(ErgSample sample, Distance reference)
    {
        if (_paceWatch is not PaceWatch watch)
        {
            return;
        }

        TimeSpan? pace = sample.CurrentSpeedMetersPerSecond is double speed
            ? TimeSpan.FromSeconds(reference.Meters / speed)
            : Domain.Measures.Pace.Calculate(sample.Distance, sample.ElapsedTime, reference)?.Time;
        if (pace is not TimeSpan now || sample.Distance.Meters == 0)
        {
            PaceState = null;
            PaceTargetText = PaceTargetLine(watch.Band, null);
            return;
        }

        (PaceVerdict verdict, bool tell) = watch.Observe(sample.ElapsedTime, now);
        PaceState = verdict;
        PaceTargetText = PaceTargetLine(watch.Band, now);
        if (tell)
        {
            OffTarget?.Invoke(this, EventArgs.Empty);
        }
    }

    private void WatchRate(ErgSample sample)
    {
        if (_rateWatch is not RateWatch watch)
        {
            IsRateOff = false;
            return;
        }

        (bool off, bool tell) = watch.Observe(sample.ElapsedTime, sample.StrokeRate);
        IsRateOff = off;
        if (tell)
        {
            OffTarget?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ShowZone(int? heartRate)
    {
        HeartRateZoneText = heartRate is int beats && _maximumHeartRate is int maximum
            ? Localized.Format(AppResources.HeartRateZoneLive, HeartRateZones.ZoneOf(beats, maximum), (int)Math.Round(100.0 * beats / maximum))
            : string.Empty;
    }

    private void ShowGhost(ErgSample sample)
    {
        if (_ghost?.MetersAt(_current!.Position, sample.ElapsedTime) is not double ghostMeters || sample.ElapsedTime <= TimeSpan.Zero)
        {
            GhostText = HasGhost ? AppResources.GhostWaiting : string.Empty;
            IsAheadOfGhost = IsBehindGhost = false;
            return;
        }

        int gap = (int)Math.Round(sample.Distance.Meters - ghostMeters);
        IsAheadOfGhost = gap >= 0;
        IsBehindGhost = gap < 0;
        string apart = _ghost.TimeAt(_current!.Position, sample.Distance.Meters) is TimeSpan ghostThere
            ? Localized.Format(AppResources.GhostGapWithTime, Math.Abs(gap), Math.Abs((ghostThere - sample.ElapsedTime).TotalSeconds).ToString("0.0", CultureInfo.CurrentCulture))
            : Localized.Format(AppResources.GhostGap, Math.Abs(gap));
        GhostText = Localized.Format(gap >= 0 ? AppResources.GhostAhead : AppResources.GhostBehind, apart);
    }

    private static string PaceTargetLine(PaceBand band, TimeSpan? now)
    {
        string target = Localized.Format(AppResources.PaceTargetLive, WorkoutFormat.PaceText(band.Target), (int)band.Margin.TotalSeconds);
        if (now is not TimeSpan pace)
        {
            return target;
        }

        string gap = (pace - band.Target).TotalSeconds.ToString("+0.0;-0.0;0.0", CultureInfo.CurrentCulture);
        return band.Judge(pace) switch
        {
            PaceVerdict.Slow => Localized.Format(AppResources.PaceSlowLive, target, gap),
            PaceVerdict.Fast => Localized.Format(AppResources.PaceFastLive, target, gap),
            _ => Localized.Format(AppResources.PaceOnLive, target),
        };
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
            if (left <= 0)
            {
                StartClock(countdownEndsAt);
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

    /// <summary>The table follows the workout: the segment just finished gets its result, the next one is marked, and a new AMRAP round starts clean.</summary>
    private void ShowRows(WorkoutProgress? progress)
    {
        if (_plan is null)
        {
            return;
        }

        if (progress?.LastResult is SegmentResult last && progress.CompletedSegments != _finishedPosition
            && _plan.SegmentAt(progress.CompletedSegments) is PlannedSegment finished)
        {
            _finishedPosition = progress.CompletedSegments;
            if (RoundOf(finished) == _shownRound)
            {
                RowOf(finished)?.Finish(last);
            }
        }

        if (_current is null)
        {
            return;
        }

        int round = RoundOf(_current);
        if (round != _shownRound)
        {
            _shownRound = round;
            foreach (LiveRowViewModel row in Rows)
            {
                row.Reset();
            }
        }

        RowOf(_current)?.MakeCurrent();
    }

    /// <summary>Which pass through the table a segment is in: always the first, except in an AMRAP.</summary>
    private int RoundOf(PlannedSegment planned) => _plan is { OneRound.Count: > 0 } plan ? (planned.Position - 1) / plan.OneRound.Count : 0;

    private LiveRowViewModel? RowOf(PlannedSegment planned)
    {
        int index = _plan is { OneRound.Count: > 0 } plan ? (planned.Position - 1) % plan.OneRound.Count : -1;
        return index >= 0 && index < Rows.Count ? Rows[index] : null;
    }

    public void Clear()
    {
        _plan = null;
        Rows.Clear();
        _finishedPosition = 0;
        _shownRound = 0;
        _current = null;
        _clockStartedAt = null;
        _readiness.Clear();
        _hasMovedThisSegment = false;
        _restEndsAt = null;
        IsResting = false;
        RestText = string.Empty;
        _countdownEndsAt = null;
        IsCountingDown = false;
        IsWaitingToStart = false;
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
        ShowPaceTarget(null);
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
            ShowPaceTarget(null);
            return;
        }

        Counter = _plan.IsAmrap
            ? Localized.Format(AppResources.CounterAmrap, current.Round, current.Position - ((current.Round - 1) * _plan.OneRound.Count), _plan.OneRound.Count)
            : Localized.Format(AppResources.CounterForTime, current.Position, _plan.OneRound.Count);
        CurrentActivity = WorkoutFormat.Activity(current.Segment);
        CurrentTarget = WorkoutFormat.Target(current.Segment.Target);
        IsOnMachine = current.Segment.Machine is not null;
        PaceLabel = current.Segment.Machine is MachineType machine ? Localized.Format(AppResources.AveragePace, machine.PaceReferenceDistance().Meters)
            : EndsByHand ? AppResources.ByHandSegmentHint
            : AppResources.ManualSegmentHint;
        CurrentPaceLabel = current.Segment.Machine is MachineType onMachine ? Localized.Format(AppResources.CurrentPace, onMachine.PaceReferenceDistance().Meters) : string.Empty;
        string rateLabel = current.Segment.Machine == MachineType.BikeErg ? AppResources.Cadence : AppResources.StrokeRate;
        StrokeRateLabel = current.Segment.TargetStrokeRate is int targetRate ? Localized.Format(AppResources.RateWithTarget, rateLabel, targetRate) : rateLabel;
        RateCapText = current.Segment.StrokeRateCap is int cap ? Localized.Format(AppResources.RateCapOver, cap) : string.Empty;
        IsOverRateCap = false;
        ShowPaceTarget(current.Segment);
        ProjectionLabel = current.Segment.Target is TimeTarget ? AppResources.ProjectedMeters : AppResources.ProjectedTime;
        RemainingLabel = current.Segment.Target switch
        {
            TimeTarget => AppResources.TimeLeft,
            CaloriesTarget => AppResources.CaloriesLeft,
            _ => AppResources.MetersLeft,
        };
        NextSegment = _plan.SegmentAt(current.Position + 1) is PlannedSegment next ? Localized.Format(AppResources.NextSegment, WorkoutFormat.Segment(next.Segment)) : AppResources.LastSegment;
    }

    private void ShowPaceTarget(WorkoutSegment? segment)
    {
        _rateWatch = segment?.Machine is not null && segment.TargetStrokeRate is int rate ? new RateWatch(rate) : null;
        IsRateOff = false;
        HeartRateZoneText = string.Empty;
        HasGhost = segment?.Machine is not null && _current is PlannedSegment current && _ghost?.MetersAt(current.Position, TimeSpan.Zero) is not null;
        GhostText = HasGhost ? AppResources.GhostWaiting : string.Empty;
        IsAheadOfGhost = IsBehindGhost = false;
        PaceBand? band = segment?.Machine is null ? null : _paceGuide.BandFor(segment);
        if (_paceWatch?.Band != band || band is null)
        {
            _paceWatch = band is null ? null : new PaceWatch(band);
        }

        HasPaceTarget = band is not null;
        PaceState = null;
        PaceTargetText = band is null ? string.Empty : PaceTargetLine(band, null);
        PaceHint = segment is not null && _paceGuide.LacksBest2K(segment) ? AppResources.PaceNoBest2K : string.Empty;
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
        DragFactor = NoFigure;
        Projection = NoFigure;
    }
}
