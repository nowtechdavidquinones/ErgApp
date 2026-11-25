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

    private WorkoutPlan? _plan;
    private PlannedSegment? _current;
    private DateTimeOffset? _clockStartedAt;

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
    public partial bool IsOnMachine { get; private set; }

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
        ShowSegment(progress.Next);
    }

    public void ShowSample(ErgLiveSample live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (_current?.Segment.Machine is not MachineType machine || machine != live.Machine)
        {
            return;
        }

        ErgSample sample = live.Sample;
        Pace = WorkoutFormat.PaceTime(Domain.Measures.Pace.Calculate(sample.Distance, sample.ElapsedTime, machine.PaceReferenceDistance()));
        SegmentTime = WorkoutFormat.Time(sample.ElapsedTime);
        Meters = sample.Distance.Meters.ToString("N0", CultureInfo.CurrentCulture);
        Watts = sample.Watts.ToString(CultureInfo.CurrentCulture);
        StrokeRate = sample.StrokeRate.ToString(CultureInfo.CurrentCulture);
        HeartRate = sample.HeartRate?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
    }

    public void Tick(DateTimeOffset now)
    {
        if (_plan is not null && _clockStartedAt is DateTimeOffset startedAt && now >= startedAt)
        {
            TotalTime = WorkoutFormat.Time(now - startedAt);
        }
    }

    public void Clear()
    {
        _plan = null;
        _current = null;
        _clockStartedAt = null;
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
        _current = current;
        ResetFigures();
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
        NextSegment = _plan.SegmentAt(current.Position + 1) is PlannedSegment next ? Localized.Format(AppResources.NextSegment, WorkoutFormat.Segment(next.Segment)) : AppResources.LastSegment;
    }

    private void ResetFigures()
    {
        Pace = NoFigure;
        SegmentTime = NoFigure;
        Meters = NoFigure;
        Watts = NoFigure;
        StrokeRate = NoFigure;
        HeartRate = NoFigure;
    }
}
