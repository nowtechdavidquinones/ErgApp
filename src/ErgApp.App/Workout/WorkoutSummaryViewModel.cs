using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.Domain.Results;

namespace ErgApp.App.Workout;

public sealed partial class WorkoutSummaryViewModel : ObservableObject
{
    public WorkoutSummaryViewModel()
    {
        Kicker = string.Empty;
        Headline = string.Empty;
        Detail = string.Empty;
    }

    [ObservableProperty]
    public partial bool HasResult { get; private set; }

    [ObservableProperty]
    public partial string Kicker { get; private set; }

    [ObservableProperty]
    public partial string Headline { get; private set; }

    [ObservableProperty]
    public partial string Detail { get; private set; }

    public ObservableCollection<string> Machines { get; } = [];

    public ObservableCollection<string> Segments { get; } = [];

    public void Show(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        WorkoutScore score = workout.Score;
        Kicker = workout.IsInterrupted ? "Entreno incompleto" : score.IsFinished ? "Entreno completado" : "Tiempo cumplido";
        Headline = score.IsFinished
            ? WorkoutFormat.Time(score.Time)
            : workout.Plan.IsAmrap
                ? $"{score.CompletedRounds} vueltas + {score.CompletedSegmentsInRound}"
                : $"{score.CompletedSegments} tramos";
        Detail = string.Join(
            " · ",
            [
                $"Total {WorkoutFormat.Time(workout.TotalTime)}",
                $"cambios {WorkoutFormat.Time(workout.TransitionTime)}",
                $"{workout.TotalDistance.Meters} m",
                $"{workout.TotalCalories} cal",
            ]);
        if (!score.IsFinished && score.PartialWork.Amount > 0)
        {
            Detail = $"+ {WorkoutFormat.Work(score.PartialWork)} del tramo cortado · {Detail}";
        }

        Machines.Clear();
        foreach (MachineSummary machine in workout.SummarizeByMachine())
        {
            Machines.Add($"{machine.Machine} · {machine.Distance.Meters} m · {WorkoutFormat.Pace(machine.AveragePace)} · {machine.AverageWatts:0} W · {machine.AverageStrokeRate:0} spm");
        }

        Segments.Clear();
        foreach (SegmentResult result in workout.Results)
        {
            Segments.Add(WorkoutFormat.Result(result));
        }

        HasResult = true;
    }

    public void Clear()
    {
        HasResult = false;
        Kicker = string.Empty;
        Headline = string.Empty;
        Detail = string.Empty;
        Machines.Clear();
        Segments.Clear();
    }
}
