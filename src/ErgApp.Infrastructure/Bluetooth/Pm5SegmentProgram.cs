using ErgApp.Concept2.Bluetooth;
using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Bluetooth;

internal static class Pm5SegmentProgram
{
    public static byte[] For(SegmentTarget target, MachineType machine)
    {
        ArgumentNullException.ThrowIfNull(target);
        EnsureWithinPm5Limits(target, machine);

        return target switch
        {
            DistanceTarget distance => Pm5WorkoutProgram.FixedDistance(distance.Distance.Meters, distance.Distance.Meters),
            TimeTarget time => Pm5WorkoutProgram.FixedTime(time.Duration, time.Duration),
            CaloriesTarget calories => Pm5WorkoutProgram.FixedCalories(calories.Calories, calories.Calories),
            _ => throw new NotSupportedException($"The PM5 cannot be programmed with a {target.GetType().Name}."),
        };
    }

    public static Pm5WorkoutType WorkoutTypeFor(SegmentTarget target) => target switch
    {
        DistanceTarget => Pm5WorkoutType.FixedDistanceSplits,
        TimeTarget => Pm5WorkoutType.FixedTimeSplits,
        CaloriesTarget => Pm5WorkoutType.FixedCalorie,
        _ => throw new NotSupportedException($"The PM5 cannot be programmed with a {target.GetType().Name}."),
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
