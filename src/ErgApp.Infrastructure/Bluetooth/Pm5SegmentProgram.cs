using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>The frames that program a piece on the PM5 and the workout type the PM5 shows once it has taken them.</summary>
internal sealed record Pm5SegmentProgram(IReadOnlyList<byte[]> Frames, Pm5WorkoutType ExpectedType)
{
    public const int MaximumSegments = 50;

    public bool IsVariableInterval => ExpectedType == Pm5WorkoutType.VariableInterval;

    /// <summary>
    /// One segment with no rest is a fixed workout, as it has always been; several segments in a row, or a rest the PM5 must count,
    /// make a variable interval workout, as in the specification's example.
    /// </summary>
    public static Pm5SegmentProgram For(IReadOnlyList<ErgInterval> segments, MachineType machine)
    {
        ArgumentNullException.ThrowIfNull(segments);
        if (segments.Count is 0 or > MaximumSegments)
        {
            throw new ArgumentOutOfRangeException(nameof(segments), segments.Count, $"A PM5 takes from 1 to {MaximumSegments} segments in one program.");
        }

        foreach (ErgInterval segment in segments)
        {
            EnsureWithinPm5Limits(segment.Target, machine);
        }

        if (segments is [{ RestAfter.Ticks: 0 } single])
        {
            SegmentTarget split = single.Split is SegmentTarget chosen && ErgTargetLimits.AllowsSplit(single.Target, chosen) ? chosen : single.Target;
            return new Pm5SegmentProgram([Fixed(single.Target, split)], FixedTypeFor(single.Target));
        }

        return new Pm5SegmentProgram(Pm5WorkoutProgram.VariableIntervals([.. segments.Select(Interval)]), Pm5WorkoutType.VariableInterval);
    }

    public static byte[] For(SegmentTarget target, MachineType machine)
    {
        ArgumentNullException.ThrowIfNull(target);
        EnsureWithinPm5Limits(target, machine);
        return Fixed(target, target);
    }

    public static Pm5WorkoutType WorkoutTypeFor(SegmentTarget target) => FixedTypeFor(target);

    private static byte[] Fixed(SegmentTarget target, SegmentTarget split) => (target, split) switch
    {
        (DistanceTarget distance, DistanceTarget part) => Pm5WorkoutProgram.FixedDistance(distance.Distance.Meters, part.Distance.Meters),
        (TimeTarget time, TimeTarget part) => Pm5WorkoutProgram.FixedTime(time.Duration, part.Duration),
        (CaloriesTarget calories, CaloriesTarget part) => Pm5WorkoutProgram.FixedCalories(calories.Calories, part.Calories),
        _ => throw new NotSupportedException($"The PM5 cannot be programmed with a {target.GetType().Name}."),
    };

    private static Pm5WorkoutType FixedTypeFor(SegmentTarget target) => target switch
    {
        DistanceTarget => Pm5WorkoutType.FixedDistanceSplits,
        TimeTarget => Pm5WorkoutType.FixedTimeSplits,
        CaloriesTarget => Pm5WorkoutType.FixedCalorie,
        _ => throw new NotSupportedException($"The PM5 cannot be programmed with a {target.GetType().Name}."),
    };

    private static Pm5Interval Interval(ErgInterval segment) => segment.Target switch
    {
        DistanceTarget distance => Pm5Interval.OfDistance(distance.Distance.Meters, segment.RestAfter),
        TimeTarget time => Pm5Interval.OfTime(time.Duration, segment.RestAfter),
        CaloriesTarget calories => Pm5Interval.OfCalories(calories.Calories, segment.RestAfter),
        _ => throw new NotSupportedException($"The PM5 cannot be programmed with a {segment.Target.GetType().Name}."),
    };

    private static void EnsureWithinPm5Limits(SegmentTarget target, MachineType machine)
    {
        if (!ErgTargetLimits.Allows(machine, target))
        {
            throw new ArgumentOutOfRangeException(
                nameof(target),
                target,
                $"The PM5 rejects this segment: distances go from {ErgTargetLimits.MinimumMeters} to {ErgTargetLimits.MaximumMetersOn(machine)} m and times from 0:20 to 9:59:59.");
        }
    }
}
