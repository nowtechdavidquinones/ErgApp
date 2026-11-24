using System.Globalization;

using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

public static class WorkoutFormat
{
    public static string Time(TimeSpan time)
    {
        string format = time >= TimeSpan.FromHours(1) ? @"h\:mm\:ss\.f" : @"m\:ss\.f";
        return time.ToString(format, CultureInfo.InvariantCulture);
    }

    public static string Segment(WorkoutSegment segment)
    {
        return $"{Activity(segment)} · {Target(segment.Target)}";
    }

    public static string Activity(WorkoutSegment segment)
    {
        return segment.Activity switch
        {
            ErgActivity erg => erg.Machine.ToString(),
            ManualActivity manual => manual.Name,
            _ => segment.Activity.ToString(),
        };
    }

    public static string Target(SegmentTarget target)
    {
        return target switch
        {
            DistanceTarget distance => $"{distance.Distance.Meters} m",
            TimeTarget time => time.Duration.ToString(time.Duration >= TimeSpan.FromHours(1) ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture),
            CaloriesTarget calories => $"{calories.Calories} cal",
            _ => target.ToString() ?? string.Empty,
        };
    }

    public static string PaceTime(Pace? pace)
    {
        return pace is Pace value ? Time(value.Time) : "--";
    }

    public static string Pace(Pace? pace)
    {
        return pace is Pace value ? $"{Time(value.Time)}/{value.ReferenceDistance.Meters} m" : "--";
    }

    public static string Result(SegmentResult result)
    {
        SegmentMeasurement measurement = result.Measurement;
        string partial = result.IsPartial ? " (cortado)" : string.Empty;
        return result.Segment.IsManual
            ? $"{Segment(result.Segment)}: {Time(measurement.ElapsedTime)}{partial}"
            : $"{Segment(result.Segment)}: {measurement.Distance.Meters} m en {Time(measurement.ElapsedTime)} · {Pace(result.AveragePace)} · {measurement.AverageStrokeRate} spm · {measurement.AverageWatts} W{partial}";
    }

    public static string Score(CompletedWorkout workout)
    {
        WorkoutScore score = workout.Score;
        if (workout.IsInterrupted)
        {
            return $"Incompleto (se perdió una máquina): {score.CompletedSegments} tramo(s)";
        }

        if (score.IsFinished)
        {
            return $"Tiempo: {Time(score.Time)}";
        }

        string work = workout.Plan.IsAmrap
            ? $"{score.CompletedRounds} vuelta(s) + {score.CompletedSegmentsInRound} tramo(s)"
            : $"{score.CompletedSegments} tramo(s)";
        return $"Resultado: {work} + {Work(score.PartialWork)}";
    }

    public static string Work(SegmentWork work)
    {
        return work.Unit == WorkUnit.Calories ? $"{work.Amount} cal" : $"{work.Amount} m";
    }

    public static string Summary(CompletedWorkout workout)
    {
        IEnumerable<string> machines = workout.SummarizeByMachine().Select(summary =>
            $"{summary.Machine}: {summary.Distance.Meters} m en {Time(summary.ActiveTime)} · {Pace(summary.AveragePace)} · {summary.AverageStrokeRate:0} spm · {summary.AverageWatts:0} W · {summary.Calories} cal");

        return string.Join(
            Environment.NewLine,
            [
                Score(workout),
                $"Tiempo total: {Time(workout.TotalTime)}",
                $"Trabajando: {Time(workout.ActiveTime)} · Transiciones: {Time(workout.TransitionTime)}",
                $"Distancia: {workout.TotalDistance.Meters} m · Calorías: {workout.TotalCalories}",
                .. machines,
            ]);
    }
}
