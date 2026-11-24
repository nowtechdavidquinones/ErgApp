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
        string target = segment.Target switch
        {
            DistanceTarget distance => $"{distance.Distance.Meters} m",
            TimeTarget time => Time(time.Duration),
            _ => segment.Target.ToString(),
        };

        string activity = segment.Activity switch
        {
            ErgActivity erg => erg.Machine.ToString(),
            ManualActivity manual => manual.Name,
            _ => segment.Activity.ToString(),
        };

        return $"{activity} · {target}";
    }

    public static string Pace(Pace? pace)
    {
        return pace is Pace value ? $"{Time(value.Time)}/{value.ReferenceDistance.Meters} m" : "--";
    }

    public static string Result(SegmentResult result)
    {
        SegmentMeasurement measurement = result.Measurement;
        return $"{Segment(result.Segment)}: {measurement.Distance.Meters} m en {Time(measurement.ElapsedTime)} · {Pace(result.AveragePace)} · {measurement.AverageStrokeRate} spm · {measurement.AverageWatts} W";
    }

    public static string Summary(CompletedWorkout workout)
    {
        IEnumerable<string> machines = workout.SummarizeByMachine().Select(summary =>
            $"{summary.Machine}: {summary.Distance.Meters} m en {Time(summary.ActiveTime)} · {Pace(summary.AveragePace)} · {summary.AverageStrokeRate:0} spm · {summary.AverageWatts:0} W · {summary.Calories} cal");

        return string.Join(
            Environment.NewLine,
            [
                $"Tiempo total: {Time(workout.TotalTime)}",
                $"Trabajando: {Time(workout.ActiveTime)} · Transiciones: {Time(workout.TransitionTime)}",
                $"Distancia: {workout.TotalDistance.Meters} m · Calorías: {workout.TotalCalories}",
                .. machines,
            ]);
    }
}
