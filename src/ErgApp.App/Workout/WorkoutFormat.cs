using System.Globalization;

using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

public static class WorkoutFormat
{
    /// <summary>
    /// Whether the big figure of a finished workout is the work rather than the clock: intervals that last a set time
    /// (30 s on, 30 s off) score the metres they covered; everything else, intervals of a set distance included, the time.
    /// </summary>
    public static bool IsScoredByWork(WorkoutPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.IsIntervals && plan.Segments.All(segment => segment.Target is TimeTarget);
    }

    public static string Time(TimeSpan time)
    {
        string format = time >= TimeSpan.FromHours(1) ? @"h\:mm\:ss\.f" : @"m\:ss\.f";
        return time.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>A target pace as typed and shown: m:ss.t.</summary>
    public static string PaceText(TimeSpan pace) => pace.ToString(@"m\:ss\.f", CultureInfo.InvariantCulture);

    /// <summary>Seconds with their sign: +5, -3, 0.</summary>
    public static string Seconds(TimeSpan seconds)
        => ((int)Math.Round(seconds.TotalSeconds)).ToString("+0;-0;0", CultureInfo.InvariantCulture);

    /// <summary>A segment's pace rule, short: «ritmo 1:55.0 ±2» or «2000 m +5 s ±2».</summary>
    public static string PaceRule(PaceTarget pace)
    {
        ArgumentNullException.ThrowIfNull(pace);
        int margin = (int)pace.Margin.TotalSeconds;
        return pace.Kind == PaceTargetKind.Fixed
            ? Localized.Format(AppResources.PaceRuleFixed, PaceText(pace.Value), margin)
            : Localized.Format(AppResources.PaceRuleFromBest2K, Seconds(pace.Value), margin);
    }

    /// <summary>A segment's power rule, short: «200 W ±5 %» or «85 % FTP ±5 %».</summary>
    public static string PowerRule(PowerTarget power)
    {
        ArgumentNullException.ThrowIfNull(power);
        return Localized.Format(power.Kind == PowerTargetKind.Fixed ? AppResources.PowerRuleFixed : AppResources.PowerRuleFromFtp, power.Value, power.MarginPercent);
    }

    /// <summary>Reads a pace typed as m:ss or m:ss.t (a comma also works for the tenths).</summary>
    public static bool TryReadPace(string? text, out TimeSpan pace)
    {
        pace = TimeSpan.Zero;
        string[] parts = (text ?? string.Empty).Trim().Replace(',', '.').Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes)
            || !decimal.TryParse(parts[1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal seconds)
            || parts[1].Split('.')[0].Length != 2 || seconds >= 60 || decimal.Round(seconds, 1) != seconds)
        {
            return false;
        }

        pace = TimeSpan.FromMinutes(minutes) + TimeSpan.FromMilliseconds((double)(seconds * 1000));
        return true;
    }

    public static string Segment(WorkoutSegment segment)
    {
        return $"{Activity(segment)} · {TargetWithRest(segment)}";
    }

    public static string TargetWithRest(WorkoutSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        List<string> parts = [Target(segment)];
        if (segment.TargetStrokeRate is int rate)
        {
            parts.Add(Localized.Format(AppResources.RateShort, rate));
        }

        if (segment.StrokeRateCap is int cap)
        {
            parts.Add(Localized.Format(AppResources.RateCapShort, cap));
        }

        if (segment.PaceTarget is PaceTarget pace)
        {
            parts.Add(PaceRule(pace));
        }

        if (segment.PowerTarget is PowerTarget power)
        {
            parts.Add(PowerRule(power));
        }

        if (segment.Split is SegmentTarget split)
        {
            parts.Add(Localized.Format(AppResources.SplitShort, Target(split)));
        }

        if (segment.HasRest)
        {
            parts.Add(Localized.Format(AppResources.RestShort, Clock(segment.RestAfter)));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>The extras the monitor reported about a segment, for the summary; empty when it reported none.</summary>
    public static string Details(SegmentMeasurement measurement)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        SegmentDetails details = measurement.Details;
        List<string> parts = [];
        if (details.StrokeCount is int strokes)
        {
            parts.Add(Localized.Format(AppResources.DetailStrokes, strokes));
        }

        if (measurement.DistancePerStroke is double perStroke)
        {
            parts.Add(Localized.Format(AppResources.DetailPerStroke, perStroke.ToString("0.0", CultureInfo.CurrentCulture)));
        }

        if (details.MaximumWatts is int maximumWatts)
        {
            parts.Add(Localized.Format(AppResources.DetailMaximumWatts, maximumWatts));
        }

        if (measurement.AverageHeartRate is int averageHeartRate)
        {
            parts.Add(Localized.Format(AppResources.DetailAverageHeartRate, averageHeartRate));
        }

        if (details.MaximumHeartRate is int maximumHeartRate)
        {
            parts.Add(Localized.Format(AppResources.DetailMaximumHeartRate, maximumHeartRate));
        }

        if (details.DragFactor is int dragFactor)
        {
            parts.Add(Localized.Format(AppResources.DetailDragFactor, dragFactor));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>A countdown or a rest: whole seconds, as m:ss.</summary>
    public static string Clock(TimeSpan time)
    {
        TimeSpan whole = TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, time.TotalSeconds)));
        return whole.ToString(whole >= TimeSpan.FromHours(1) ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
    }

    public static string MachineName(MachineType machine)
    {
        return machine switch
        {
            MachineType.RowErg => AppResources.ActivityRow,
            MachineType.SkiErg => AppResources.ActivitySki,
            MachineType.BikeErg => AppResources.ActivityBike,
            _ => machine.ToString(),
        };
    }

    public static string Activity(WorkoutSegment segment)
    {
        return segment.Activity switch
        {
            ErgActivity erg => erg.Machine.ToString(),
            ManualActivity manual when segment.LoadKilograms is double load => $"{manual.Name} · {Kilograms(load)}",
            ManualActivity manual => manual.Name,
            _ => segment.Activity.ToString(),
        };
    }

    public static string Kilograms(double load) => $"{load.ToString("0.#", CultureInfo.CurrentCulture)} kg";

    /// <summary>The segment's target; a station counted in calories off a Concept2 (an air bike) says calories, not repetitions.</summary>
    public static string Target(WorkoutSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        return segment.Target is RepsTarget count && CountsCalories(segment) ? $"{count.Repetitions} cal" : Target(segment.Target);
    }

    public static bool CountsCalories(WorkoutSegment segment)
        => segment?.Activity is ManualActivity { Movement: string code } && Movements.Find(code)?.Measure == MovementMeasure.Calories;

    public static string Target(SegmentTarget target)
    {
        return target switch
        {
            DistanceTarget distance => $"{distance.Distance.Meters} m",
            TimeTarget time => time.Duration.ToString(time.Duration >= TimeSpan.FromHours(1) ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture),
            CaloriesTarget calories => $"{calories.Calories} cal",
            RepsTarget repetitions => Localized.Format(AppResources.RepetitionsShort, repetitions.Repetitions),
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
        string repetitions = result.IsPartial && measurement.Repetitions is int done ? $" · {Localized.Format(AppResources.RepetitionsShort, done)}" : string.Empty;
        return result.Segment.IsManual
            ? $"{Segment(result.Segment)}: {Time(measurement.ElapsedTime)}{repetitions}{partial}"
            : Localized.Format(
                AppResources.ResultLine,
                Segment(result.Segment),
                measurement.Distance.Meters,
                Time(measurement.ElapsedTime),
                Pace(result.AveragePace),
                measurement.AverageStrokeRate,
                measurement.AverageWatts) + DetailsSuffix(measurement) + partial;
    }

    private static string DetailsSuffix(SegmentMeasurement measurement)
    {
        string details = Details(measurement);
        return details.Length == 0 ? string.Empty : $" · {details}";
    }

    public static string Work(SegmentWork work)
    {
        return work.Unit switch
        {
            WorkUnit.Calories => $"{work.Amount} cal",
            WorkUnit.Repetitions => Localized.Format(AppResources.RepetitionsShort, work.Amount),
            _ => $"{work.Amount} m",
        };
    }
}
