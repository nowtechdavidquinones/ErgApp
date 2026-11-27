using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Ergs;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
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

    public LiveWorkoutViewModel()
    {
        Clear();
    }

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
    [NotifyPropertyChangedFor(nameof(IsManual))]
    public partial bool IsOnMachine { get; private set; }

    public bool IsManual => !IsOnMachine && _current is not null;

    public void Start(WorkoutPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        _plan = plan;
        _clockStartedAt = null;
        ShowSegment(plan.SegmentAt(1));
        Counter = AppResources.ConnectingMachines;
        TotalTime = WorkoutFormat.Time(TimeSpan.Zero);
    }

    public void ShowProgress(WorkoutProgress progress, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(progress);
        _clockStartedAt ??= now;
        _restEndsAt = progress.IsRestingAt(now) ? progress.RestEndsAt : null;
        ShowSegment(progress.Next);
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
        HeartRate = sample.HeartRate?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        if (!_hasMovedThisSegment && (sample.ElapsedTime > TimeSpan.Zero || sample.Distance.Meters > 0))
        {
            _hasMovedThisSegment = true;
            ShowReadiness();
        }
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
        IsWaitingForMachine = readiness == ErgReadiness.Preparing && !IsResting;
        IsMachineReady = readiness == ErgReadiness.Ready && !_hasMovedThisSegment && !IsResting;
        MustStopMachine = readiness == ErgReadiness.StopToReprogram;
        ReadinessText = readiness switch
        {
            ErgReadiness.Preparing => Localized.Format(AppResources.ReadyWait, machineName),
            ErgReadiness.Ready when !_hasMovedThisSegment => Localized.Format(AppResources.ReadyGo, machineName),
            ErgReadiness.StopToReprogram => Localized.Format(AppResources.ReadyStop, machineName),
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

    /// <summary>Moves the clocks on; true when a rest has just ended, so the athlete can be told to go.</summary>
    public bool Tick(DateTimeOffset now)
    {
        if (_plan is not null && _clockStartedAt is DateTimeOffset startedAt && now >= startedAt)
        {
            TotalTime = WorkoutFormat.Time(now - startedAt);
        }

        bool wasResting = IsResting;
        ShowRest(now);
        return wasResting && !IsResting;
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
        _current = null;
        _clockStartedAt = null;
        _readiness.Clear();
        _hasMovedThisSegment = false;
        _restEndsAt = null;
        IsResting = false;
        RestText = string.Empty;
        IsFinished = false;
        ReadinessText = string.Empty;
        IsWaitingForMachine = false;
        IsMachineReady = false;
        MustStopMachine = false;
        CurrentPaceLabel = string.Empty;
        RemainingLabel = string.Empty;
        StrokeRateLabel = AppResources.StrokeRate;
        TotalTime = WorkoutFormat.Time(TimeSpan.Zero);
        Counter = string.Empty;
        CurrentActivity = string.Empty;
        CurrentTarget = string.Empty;
        NextSegment = string.Empty;
        PaceLabel = string.Empty;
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
        if (_plan is null || current is null)
        {
            Counter = AppResources.Saving;
            CurrentActivity = string.Empty;
            CurrentTarget = string.Empty;
            NextSegment = string.Empty;
            IsOnMachine = false;
            return;
        }

        Counter = _plan.IsAmrap
            ? Localized.Format(AppResources.CounterAmrap, current.Round, current.Position - ((current.Round - 1) * _plan.OneRound.Count), _plan.OneRound.Count)
            : Localized.Format(AppResources.CounterForTime, current.Position, _plan.OneRound.Count);
        CurrentActivity = WorkoutFormat.Activity(current.Segment);
        CurrentTarget = WorkoutFormat.Target(current.Segment.Target);
        IsOnMachine = current.Segment.Machine is not null;
        PaceLabel = current.Segment.Machine is MachineType machine ? Localized.Format(AppResources.AveragePace, machine.PaceReferenceDistance().Meters) : AppResources.ManualSegmentHint;
        CurrentPaceLabel = current.Segment.Machine is MachineType onMachine ? Localized.Format(AppResources.CurrentPace, onMachine.PaceReferenceDistance().Meters) : string.Empty;
        StrokeRateLabel = current.Segment.Machine == MachineType.BikeErg ? AppResources.Cadence : AppResources.StrokeRate;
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
    }
}
