using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

/// <summary>A segment in the workout table: done with its time and pace, the one being done with its figures live, or still to come.</summary>
public sealed partial class LiveRowViewModel : ObservableObject
{
    private const string NoFigure = "—";

    internal LiveRowViewModel(int number, WorkoutSegment segment)
    {
        Number = number;
        Segment = segment;
        Activity = segment.Machine is MachineType machine ? WorkoutFormat.MachineName(machine) : WorkoutFormat.Activity(segment);
        Reset();
    }

    public int Number { get; }

    public WorkoutSegment Segment { get; }

    public string Activity { get; }

    [ObservableProperty]
    public partial string Target { get; private set; }

    [ObservableProperty]
    public partial string Time { get; private set; }

    [ObservableProperty]
    public partial string Pace { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUpcoming))]
    public partial bool IsDone { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUpcoming))]
    public partial bool IsCurrent { get; private set; }

    public bool IsUpcoming => !IsDone && !IsCurrent;

    internal void Reset()
    {
        IsDone = false;
        IsCurrent = false;
        Target = WorkoutFormat.Target(Segment.Target);
        Time = NoFigure;
        Pace = NoFigure;
    }

    internal void MakeCurrent()
    {
        if (!IsCurrent)
        {
            Reset();
            IsCurrent = true;
        }
    }

    internal void Finish(SegmentResult result)
    {
        SegmentMeasurement measurement = result.Measurement;
        IsCurrent = false;
        IsDone = true;
        Target = WorkoutFormat.Target(Segment.Target);
        Time = WorkoutFormat.Time(measurement.ElapsedTime);
        Pace = PaceOf(measurement.Distance, measurement.ElapsedTime);
    }

    /// <summary>The figures of the segment being done: how far into its target, its time and its pace so far.</summary>
    internal void ShowLive(ErgSample sample)
    {
        Target = Segment.Target switch
        {
            DistanceTarget distance => $"{sample.Distance.Meters.ToString(CultureInfo.CurrentCulture)} / {distance.Distance.Meters.ToString(CultureInfo.CurrentCulture)} m",
            CaloriesTarget calories when sample.Calories is int done => $"{done.ToString(CultureInfo.CurrentCulture)} / {calories.Calories.ToString(CultureInfo.CurrentCulture)} cal",
            _ => WorkoutFormat.Target(Segment.Target),
        };
        Time = WorkoutFormat.Time(sample.ElapsedTime);
        Pace = PaceOf(sample.Distance, sample.ElapsedTime);
    }

    private string PaceOf(Distance distance, TimeSpan time)
    {
        return Segment.Machine is MachineType machine && Domain.Measures.Pace.Calculate(distance, time, machine.PaceReferenceDistance()) is Pace pace
            ? WorkoutFormat.Time(pace.Time)
            : NoFigure;
    }
}
