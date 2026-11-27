using System.Globalization;

using ErgApp.App.Resources.Strings;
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
        return $"{Activity(segment)} · {TargetWithRest(segment)}";
    }

    public static string TargetWithRest(WorkoutSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        return segment.HasRest ? $"{Target(segment.Target)} · {Localized.Format(AppResources.RestShort, Clock(segment.RestAfter))}" : Target(segment.Target);
    }

    /// <summary>A countdown or a rest: whole seconds, as m:ss.</summary>
    public static string Clock(TimeSpan time)
    {
        TimeSpan whole = TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, time.TotalSeconds)));
        return whole.ToString(whole >= TimeSpan.FromHours(1) ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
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
        string partial = result.IsPartial ? AppResources.CutSuffix : string.Empty;
        return result.Segment.IsManual
            ? $"{Segment(result.Segment)}: {Time(measurement.ElapsedTime)}{partial}"
            : Localized.Format(
                AppResources.ResultLine,
                Segment(result.Segment),
                measurement.Distance.Meters,
                Time(measurement.ElapsedTime),
                Pace(result.AveragePace),
                measurement.AverageStrokeRate,
                measurement.AverageWatts) + partial;
    }

    public static string Work(SegmentWork work)
    {
        return work.Unit == WorkUnit.Calories ? $"{work.Amount} cal" : $"{work.Amount} m";
    }
}
